using System.Collections.Concurrent;
using Microsoft.Win32.SafeHandles;

namespace Slopia.Core.Sprites;

/// <summary>
/// Metadados de um objeto ("Thing") lido de um arquivo Tibia / OpenTibia .dat
/// (suporta Protocolo 8.60 não-estendido, Protocolo 10.41 estendido e Protocolo 10.57–11.00 com FrameGroups!).
/// </summary>
public sealed class OtspThingType
{
    public required int Id { get; init; }
    public required byte Width { get; init; }
    public required byte Height { get; init; }
    public required byte Layers { get; init; }
    public required byte PatternX { get; init; }
    public required byte PatternY { get; init; }
    public required byte PatternZ { get; init; }
    public required byte Phases { get; init; }
    public required uint[] Sprites { get; init; }

    /// <summary>
    /// Grupo secundário de caminhada para Outfits com FrameGroups (Tibia 10.57+ / tibia1000).
    /// Quando presente, <c>this</c> representa o grupo Idle (parado) e <see cref="WalkGroup"/> o ciclo de passos!
    /// </summary>
    public OtspThingType? WalkGroup { get; init; }

    public uint GetSpriteId(int w, int h, int layer, int x, int y, int z, int phase)
    {
        if (Sprites.Length == 0)
            return 0;

        var safePh = Phases > 0 ? ((phase % Phases) + Phases) % Phases : 0;
        var safeZ = PatternZ > 0 ? Math.Clamp(z, 0, PatternZ - 1) : 0;
        var safeY = PatternY > 0 ? Math.Clamp(y, 0, PatternY - 1) : 0;
        var safeX = PatternX > 0 ? Math.Clamp(x, 0, PatternX - 1) : 0;
        var safeL = Layers > 0 ? Math.Clamp(layer, 0, Layers - 1) : 0;

        var idx = ((((((safePh * PatternZ + safeZ) * PatternY + safeY) * PatternX + safeX) * Layers + safeL) * Height + h) * Width + w);
        return (uint)idx < (uint)Sprites.Length ? Sprites[idx] : 0;
    }
}

/// <summary>
/// Leitor binário 100% gerenciado e multiplataforma (Windows/Linux) de pacotes de sprites Tibia / OpenTibia:
/// - Carrega automaticamente o pacote completo da pasta <c>pixelart/</c> (<c>Tibia.dat</c> + <c>Tibia.spr</c>, 8.60 ou 10.98/11.00)
///   via <see cref="Preferred"/> com leitura RandomAccess Zero-LOH (0 MB de heap para o arquivo .spr bruto!),
///   mantendo <see cref="Default"/> apontado para o pacote CC-BY-4.0 (<c>data/sprites/otsp/</c>) como fallback universal.
/// </summary>
public sealed class OtspSpritePack : IDisposable
{
    public const int SpriteTileSize = 32;

    private static readonly Lazy<OtspSpritePack?> DefaultInstance = new(TryLoadDefaultInternal, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<OtspSpritePack?> PixelArtInstance = new(TryLoadPixelArtInternal, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Pacote base CC-BY-4.0 empacotado em <c>data/sprites/otsp/</c>.</summary>
    public static OtspSpritePack? Default => DefaultInstance.Value;

    /// <summary>Pacote completo de cliente Tibia descoberto na pasta <c>pixelart/</c> (quando disponível localmente).</summary>
    public static OtspSpritePack? PixelArtPack => PixelArtInstance.Value;

    /// <summary>Pacote ativo preferencial para toda a arte do jogo (<c>pixelart/</c> quando presente, senão <c>otsp</c>).</summary>
    public static OtspSpritePack? Preferred => PixelArtPack ?? Default;

    public uint DatSignature { get; }
    public uint SprSignature { get; }
    public int ItemCount { get; }
    public int OutfitCount { get; }
    public int EffectCount { get; }
    public int MissileCount { get; }
    public uint SpriteCount { get; }
    public bool IsExtended { get; }

    /// <summary>True quando carregado de um pacote completo Tibia (<c>pixelart/</c>) com catálogo completo de itens e criaturas.</summary>
    public bool IsFullTibiaClientPack => ItemCount >= 10000 && OutfitCount >= 300;

    private readonly Dictionary<int, OtspThingType> _items;
    private readonly Dictionary<int, OtspThingType> _outfits;
    private readonly Dictionary<int, OtspThingType> _effects;
    private readonly Dictionary<int, OtspThingType> _missiles;
    private readonly byte[]? _sprBytes;
    private readonly SafeFileHandle? _sprHandle;
    private readonly long _sprLength;
    private readonly ConcurrentDictionary<uint, byte[]?> _spriteCache = new();

    private OtspSpritePack(
        uint datSignature,
        uint sprSignature,
        int itemCount,
        int outfitCount,
        int effectCount,
        int missileCount,
        uint spriteCount,
        bool isExtended,
        Dictionary<int, OtspThingType> items,
        Dictionary<int, OtspThingType> outfits,
        Dictionary<int, OtspThingType> effects,
        Dictionary<int, OtspThingType> missiles,
        byte[]? sprBytes,
        SafeFileHandle? sprHandle,
        long sprLength)
    {
        DatSignature = datSignature;
        SprSignature = sprSignature;
        ItemCount = itemCount;
        OutfitCount = outfitCount;
        EffectCount = effectCount;
        MissileCount = missileCount;
        SpriteCount = spriteCount;
        IsExtended = isExtended;
        _items = items;
        _outfits = outfits;
        _effects = effects;
        _missiles = missiles;
        _sprBytes = sprBytes;
        _sprHandle = sprHandle;
        _sprLength = sprLength;
    }

    public static string? ResolveDefaultPackDirectory()
    {
        string[] relativeCandidates =
        [
            Path.Combine("arquivos", "data", "sprites", "otsp"),
            Path.Combine("data", "sprites", "otsp"),
            Path.Combine("sprites", "otsp")
        ];

        string[] roots = [AppContext.BaseDirectory, Directory.GetCurrentDirectory()];

        foreach (var startRoot in roots)
        {
            if (string.IsNullOrWhiteSpace(startRoot))
                continue;

            var dir = new DirectoryInfo(startRoot);
            for (var depth = 0; depth < 7 && dir is not null; depth++, dir = dir.Parent)
            {
                foreach (var rel in relativeCandidates)
                {
                    var candidate = Path.Combine(dir.FullName, rel);
                    if (File.Exists(Path.Combine(candidate, "otsp.dat")) &&
                        File.Exists(Path.Combine(candidate, "otsp.spr")))
                    {
                        return candidate;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Localiza a pasta <c>pixelart/</c> com os assets completos de referência do Tibia (10.98 / 8.60).
    /// </summary>
    public static (string DatPath, string SprPath)? ResolvePixelArtPackFiles()
    {
        var envDir = Environment.GetEnvironmentVariable("SLOPIA_PIXELART_DIR");
        if (!string.IsNullOrWhiteSpace(envDir))
        {
            var envDat = Path.Combine(envDir, "Tibia.dat");
            var envSpr = Path.Combine(envDir, "Tibia.spr");
            if (File.Exists(envDat) && File.Exists(envSpr))
                return (envDat, envSpr);
        }

        // Ordem de preferência dentro de pixelart/: pacotes Tibia completos (10.98 HD completo -> CaterOT 10 -> Cliente 10x -> Tibia 8.6 clássico)
        string[] preferredSubdirs =
        [
            Path.Combine("pixelart", "Clientes", "tibia1000", "tibia1000"),
            Path.Combine("pixelart", "Clientes", "CaterOT Client_10v3"),
            Path.Combine("pixelart", "Clientes", "Cliente 10x"),
            Path.Combine("pixelart", "Clientes", "tibia1000", "tibia1000", "download"),
            Path.Combine("pixelart", "Clientes", "tibia 8.6"),
            "pixelart"
        ];

        string[] roots = [AppContext.BaseDirectory, Directory.GetCurrentDirectory()];
        foreach (var startRoot in roots)
        {
            if (string.IsNullOrWhiteSpace(startRoot))
                continue;

            var dir = new DirectoryInfo(startRoot);
            for (var depth = 0; depth < 7 && dir is not null; depth++, dir = dir.Parent)
            {
                foreach (var sub in preferredSubdirs)
                {
                    var candidate = Path.Combine(dir.FullName, sub);
                    var dat = Path.Combine(candidate, "Tibia.dat");
                    var spr = Path.Combine(candidate, "Tibia.spr");
                    if (File.Exists(dat) && File.Exists(spr))
                        return (dat, spr);
                }
            }
        }

        return null;
    }

    private static OtspSpritePack? TryLoadDefaultInternal()
    {
        var dir = ResolveDefaultPackDirectory();
        if (dir is null)
            return null;

        try
        {
            return LoadFromDirectory(dir);
        }
        catch
        {
            return null;
        }
    }

    private static OtspSpritePack? TryLoadPixelArtInternal()
    {
        var files = ResolvePixelArtPackFiles();
        if (files is null)
            return null;

        try
        {
            return Load(files.Value.DatPath, files.Value.SprPath);
        }
        catch
        {
            return null;
        }
    }

    public static OtspSpritePack LoadFromDirectory(string directory)
    {
        var tibiaDat = Path.Combine(directory, "Tibia.dat");
        var tibiaSpr = Path.Combine(directory, "Tibia.spr");
        if (File.Exists(tibiaDat) && File.Exists(tibiaSpr))
            return Load(tibiaDat, tibiaSpr);

        var datPath = Path.Combine(directory, "otsp.dat");
        var sprPath = Path.Combine(directory, "otsp.spr");
        return Load(datPath, sprPath);
    }

    public static OtspSpritePack Load(string datPath, string sprPath)
    {
        var datBytes = File.ReadAllBytes(datPath);
        var sprInfo = new FileInfo(sprPath);
        var sprLen = sprInfo.Length;

        byte[]? sprBytes = null;
        SafeFileHandle? sprHandle = null;
        Span<byte> header = stackalloc byte[8];

        // Para arquivos pequenos (<= 16 MB, como otsp.spr), carrega em RAM;
        // Para pacotes grandes (50..300 MB, como Tibia.spr em pixelart/), usa RandomAccess thread-safe Zero-LOH!
        if (sprLen <= 16 * 1024 * 1024)
        {
            sprBytes = File.ReadAllBytes(sprPath);
            sprBytes.AsSpan(0, Math.Min(8, sprBytes.Length)).CopyTo(header);
        }
        else
        {
            sprHandle = File.OpenHandle(sprPath, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.RandomAccess);
            _ = RandomAccess.Read(sprHandle, header, 0);
        }

        var sprSig = BitConverter.ToUInt32(header[..4]);

        // Detecta automaticamente o protocolo binário do .dat (10.57+ FrameGroups vs 10.41 Extended vs 8.60 Classic)
        if (TryParseDat(datBytes, isExtended: true, hasFrameGroups: true, hasFrameDurations: true, out var parsed) ||
            TryParseDat(datBytes, isExtended: true, hasFrameGroups: false, hasFrameDurations: false, out parsed) ||
            TryParseDat(datBytes, isExtended: false, hasFrameGroups: false, hasFrameDurations: false, out parsed))
        {
            var isExt = parsed.IsExtended;
            var sprCount = isExt
                ? BitConverter.ToUInt32(header.Slice(4, 4))
                : BitConverter.ToUInt16(header.Slice(4, 2));

            return new OtspSpritePack(
                parsed.DatSig,
                sprSig,
                parsed.ItemCount,
                parsed.OutfitCount,
                parsed.EffectCount,
                parsed.MissileCount,
                sprCount,
                isExt,
                parsed.Items,
                parsed.Outfits,
                parsed.Effects,
                parsed.Missiles,
                sprBytes,
                sprHandle,
                sprLen);
        }

        sprHandle?.Dispose();
        throw new InvalidDataException($"Formato de arquivo .dat nao reconhecido: {datPath}");
    }

    private readonly record struct ParsedDatResult(
        uint DatSig,
        int ItemCount,
        int OutfitCount,
        int EffectCount,
        int MissileCount,
        bool IsExtended,
        Dictionary<int, OtspThingType> Items,
        Dictionary<int, OtspThingType> Outfits,
        Dictionary<int, OtspThingType> Effects,
        Dictionary<int, OtspThingType> Missiles);

    private static bool TryParseDat(
        byte[] datBytes,
        bool isExtended,
        bool hasFrameGroups,
        bool hasFrameDurations,
        out ParsedDatResult result)
    {
        result = default;
        try
        {
            using var ms = new MemoryStream(datBytes, writable: false);
            using var br = new BinaryReader(ms);

            var datSig = br.ReadUInt32();
            var itemCount = br.ReadUInt16();
            var outfitCount = br.ReadUInt16();
            var effectCount = br.ReadUInt16();
            var missileCount = br.ReadUInt16();

            var items = new Dictionary<int, OtspThingType>(itemCount);
            for (var id = 100; id <= itemCount; id++)
                items[id] = ReadThing(br, id, isOutfit: false, isExtended, hasFrameGroups: false, hasFrameDurations);

            var outfits = new Dictionary<int, OtspThingType>(outfitCount);
            for (var id = 1; id <= outfitCount; id++)
                outfits[id] = ReadThing(br, id, isOutfit: true, isExtended, hasFrameGroups, hasFrameDurations);

            var effects = new Dictionary<int, OtspThingType>(effectCount);
            for (var id = 1; id <= effectCount; id++)
                effects[id] = ReadThing(br, id, isOutfit: false, isExtended, hasFrameGroups: false, hasFrameDurations);

            var missiles = new Dictionary<int, OtspThingType>(missileCount);
            for (var id = 1; id <= missileCount; id++)
                missiles[id] = ReadThing(br, id, isOutfit: false, isExtended, hasFrameGroups: false, hasFrameDurations);

            if (ms.Position != datBytes.Length)
                return false;

            result = new ParsedDatResult(datSig, itemCount, outfitCount, effectCount, missileCount, isExtended, items, outfits, effects, missiles);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static OtspThingType ReadThing(
        BinaryReader br,
        int id,
        bool isOutfit,
        bool isExtended,
        bool hasFrameGroups,
        bool hasFrameDurations)
    {
        if (isExtended)
        {
            while (true)
            {
                var attr = br.ReadByte();
                if (attr == 0xFF)
                    break;

                switch (attr)
                {
                    case 0x00: // Ground speed
                    case 0x08: // Writable
                    case 0x09: // WritableOnce
                    case 0x1A: // Elevation
                    case 0x1D: // MinimapColor
                    case 0x1E: // LensHelp
                    case 0x21: // Cloth
                    case 0x23: // DefaultAction
                        _ = br.ReadUInt16();
                        break;

                    case 0x16: // Light (10.x)
                    case 0x19: // Displacement (10.x)
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        break;

                    case 0x22: // Market (10.x)
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        var nameLen = br.ReadUInt16();
                        if (nameLen > 0)
                            _ = br.ReadBytes(nameLen);
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        break;
                }
            }
        }
        else
        {
            // Protocolo 8.60 clássico
            while (true)
            {
                var attr = br.ReadByte();
                if (attr == 0xFF)
                    break;

                switch (attr)
                {
                    case 0x00: // Ground speed
                    case 0x08: // Writable
                    case 0x09: // WritableOnce
                    case 0x19: // Elevation (8.60)
                    case 0x1C: // MinimapColor (8.60)
                    case 0x1D: // LensHelp (8.60)
                    case 0x20: // Cloth (8.60)
                        _ = br.ReadUInt16();
                        break;

                    case 0x15: // Light (8.60)
                    case 0x18: // Displacement (8.60)
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        break;

                    case 0x21: // Market (se presente)
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        var nameLen = br.ReadUInt16();
                        if (nameLen > 0)
                            _ = br.ReadBytes(nameLen);
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        break;
                }
            }
        }

        if (isOutfit && hasFrameGroups)
        {
            var groupCount = br.ReadByte();
            OtspThingType? idleGroup = null;
            OtspThingType? walkGroup = null;

            for (var g = 0; g < groupCount; g++)
            {
                var groupType = br.ReadByte(); // 0 = Idle, 1 = Moving
                var grp = ReadSingleGroup(br, id, isExtended, hasFrameDurations);
                if (groupType == 0 || idleGroup is null)
                    idleGroup ??= grp;
                if (groupType == 1)
                    walkGroup = grp;
            }

            var primary = idleGroup ?? walkGroup ?? new OtspThingType
            {
                Id = id, Width = 1, Height = 1, Layers = 1, PatternX = 1, PatternY = 1, PatternZ = 1, Phases = 1, Sprites = []
            };

            if (walkGroup is not null && !ReferenceEquals(primary, walkGroup))
            {
                return new OtspThingType
                {
                    Id = primary.Id,
                    Width = primary.Width,
                    Height = primary.Height,
                    Layers = primary.Layers,
                    PatternX = primary.PatternX,
                    PatternY = primary.PatternY,
                    PatternZ = primary.PatternZ,
                    Phases = primary.Phases,
                    Sprites = primary.Sprites,
                    WalkGroup = walkGroup
                };
            }

            return primary;
        }

        return ReadSingleGroup(br, id, isExtended, hasFrameDurations);
    }

    private static OtspThingType ReadSingleGroup(BinaryReader br, int id, bool isExtended, bool hasFrameDurations)
    {
        var w = br.ReadByte();
        var h = br.ReadByte();
        if (w > 1 || h > 1)
            _ = br.ReadByte(); // exactSize

        var layers = br.ReadByte();
        var px = br.ReadByte();
        var py = br.ReadByte();
        var pz = br.ReadByte();
        var phases = br.ReadByte();

        if (hasFrameDurations && phases > 1)
        {
            _ = br.ReadByte();  // async
            _ = br.ReadInt32(); // loopCount
            _ = br.ReadSByte(); // startPhase
            for (var k = 0; k < phases; k++)
            {
                _ = br.ReadUInt32(); // minDuration
                _ = br.ReadUInt32(); // maxDuration
            }
        }

        var total = w * h * layers * px * py * pz * phases;
        if (total < 0 || total > 16384)
            throw new InvalidDataException("Contagem de sprites invalida.");

        var sprites = new uint[total];
        if (isExtended)
        {
            for (var i = 0; i < total; i++)
                sprites[i] = br.ReadUInt32();
        }
        else
        {
            for (var i = 0; i < total; i++)
                sprites[i] = br.ReadUInt16();
        }

        return new OtspThingType
        {
            Id = id,
            Width = w,
            Height = h,
            Layers = layers,
            PatternX = px,
            PatternY = py,
            PatternZ = pz,
            Phases = phases,
            Sprites = sprites
        };
    }

    public bool TryGetItem(int itemId, out OtspThingType thing) => _items.TryGetValue(itemId, out thing!);
    public bool TryGetOutfit(int outfitId, out OtspThingType thing) => _outfits.TryGetValue(outfitId, out thing!);
    public bool TryGetEffect(int effectId, out OtspThingType thing) => _effects.TryGetValue(effectId, out thing!);
    public bool TryGetMissile(int missileId, out OtspThingType thing) => _missiles.TryGetValue(missileId, out thing!);

    /// <summary>
    /// Decodifica um tile 32×32 do <c>.spr</c> em RGBA 32-bit (4096 bytes) com cache thread-safe.
    /// Retorna null se a sprite estiver vazia/transparente.
    /// </summary>
    public byte[]? DecodeSprite32(uint spriteId)
    {
        if (spriteId == 0 || spriteId > SpriteCount)
            return null;

        return _spriteCache.GetOrAdd(spriteId, DecodeSprite32Uncached);
    }

    private byte[]? DecodeSprite32Uncached(uint spriteId)
    {
        var headerBytes = IsExtended ? 8L : 6L;
        var tableOffset = headerBytes + ((long)(spriteId - 1) * 4L);
        if (tableOffset + 4 > _sprLength)
            return null;

        uint offsetU32;
        if (_sprBytes is not null)
        {
            offsetU32 = BitConverter.ToUInt32(_sprBytes, (int)tableOffset);
        }
        else if (_sprHandle is not null)
        {
            Span<byte> offBuf = stackalloc byte[4];
            if (RandomAccess.Read(_sprHandle, offBuf, tableOffset) < 4)
                return null;
            offsetU32 = BitConverter.ToUInt32(offBuf);
        }
        else
        {
            return null;
        }

        var offset = (long)offsetU32;
        if (offset == 0 || offset + 5 > _sprLength)
            return null;

        if (_sprBytes is not null)
        {
            var dataSize = BitConverter.ToUInt16(_sprBytes, (int)offset + 3);
            var pos = (int)offset + 5;
            var end = Math.Min(_sprBytes.Length, pos + dataSize);
            return DecodeRlePixels(_sprBytes.AsSpan(pos, Math.Max(0, end - pos)));
        }
        else
        {
            Span<byte> head5 = stackalloc byte[5];
            if (RandomAccess.Read(_sprHandle!, head5, offset) < 5)
                return null;
            var dataSize = BitConverter.ToUInt16(head5.Slice(3, 2));
            if (dataSize == 0)
                return null;
            var maxRead = (int)Math.Min(dataSize, _sprLength - (offset + 5));
            if (maxRead <= 0)
                return null;
            Span<byte> rle = maxRead <= 4096 ? stackalloc byte[maxRead] : new byte[maxRead];
            var read = RandomAccess.Read(_sprHandle!, rle, offset + 5);
            return DecodeRlePixels(rle[..read]);
        }
    }

    private static byte[]? DecodeRlePixels(ReadOnlySpan<byte> rle)
    {
        var rgba = new byte[SpriteTileSize * SpriteTileSize * 4];
        var pos = 0;
        var end = rle.Length;
        var pix = 0;
        var hasOpaque = false;

        while (pos + 4 <= end && pix < 1024)
        {
            var transparent = BitConverter.ToUInt16(rle.Slice(pos, 2));
            pos += 2;
            var colored = BitConverter.ToUInt16(rle.Slice(pos, 2));
            pos += 2;

            pix += transparent;
            for (var i = 0; i < colored && pix < 1024 && pos + 3 <= end; i++)
            {
                var bi = pix * 4;
                rgba[bi] = rle[pos];
                rgba[bi + 1] = rle[pos + 1];
                rgba[bi + 2] = rle[pos + 2];
                rgba[bi + 3] = 255;
                pos += 3;
                pix++;
                hasOpaque = true;
            }
        }

        return hasOpaque ? rgba : null;
    }

    public bool TryComposeItem(int itemId, out int width, out int height, out byte[] rgba, int phase = 0, int patternX = 0, int patternY = 0)
    {
        if (!_items.TryGetValue(itemId, out var thing))
        {
            width = 0;
            height = 0;
            rgba = [];
            return false;
        }

        return ComposeThingBasic(thing, out width, out height, out rgba, phase, patternX, patternY, patternZ: 0);
    }

    public bool TryComposeEffect(int effectId, int phase, out int width, out int height, out byte[] rgba)
    {
        if (!_effects.TryGetValue(effectId, out var thing))
        {
            width = 0;
            height = 0;
            rgba = [];
            return false;
        }

        return ComposeThingBasic(thing, out width, out height, out rgba, phase, patternX: 0, patternY: 0, patternZ: 0);
    }

    public bool TryComposeMissile(int missileId, int patternX, int patternY, out int width, out int height, out byte[] rgba)
    {
        if (!_missiles.TryGetValue(missileId, out var thing))
        {
            width = 0;
            height = 0;
            rgba = [];
            return false;
        }

        return ComposeThingBasic(thing, out width, out height, out rgba, phase: 0, patternX, patternY, patternZ: 0);
    }

    /// <summary>
    /// Compõe um Outfit 4-direcional (com suporte automático a FrameGroup 1 de caminhada em Tibia 10.98!):
    /// <paramref name="tibiaDirection"/> segue o padrão OpenTibia: 0 = Norte, 1 = Leste, 2 = Sul, 3 = Oeste.
    /// <paramref name="phase"/> 0 = parado (IdleGroup), 1..3 = ciclo real de passos (WalkGroup)!
    /// </summary>
    public bool TryComposeOutfit(
        int outfitId,
        int tibiaDirection,
        int phase,
        out int width,
        out int height,
        out byte[] rgba,
        int addonMask = 0,
        (byte R, byte G, byte B)? headColor = null,
        (byte R, byte G, byte B)? primaryColor = null,
        (byte R, byte G, byte B)? secondaryColor = null,
        (byte R, byte G, byte B)? detailColor = null)
    {
        if (!_outfits.TryGetValue(outfitId, out var baseThing))
        {
            width = 0;
            height = 0;
            rgba = [];
            return false;
        }

        // Seleciona o grupo e o quadro exato de caminhada em 4 direções:
        // - Quando há WalkGroup separado (Tibia 10.57+ / tibia1000):
        //   phase 0 -> IdleGroup[0] (parado/neutro)
        //   phase 1 -> WalkGroup[0] ou WalkGroup[1] (passo perna direita)
        //   phase 2 -> WalkGroup[meio] (ou IdleGroup[0] em criaturas de 2 fases de passo)
        //   phase 3 -> WalkGroup[3/4] (ou WalkGroup[1] em criaturas de 2 fases de passo)
        var thing = baseThing;
        var effectivePhase = phase;
        if (baseThing.WalkGroup is { Phases: > 0 } wg)
        {
            var step = ((phase % 4) + 4) % 4;
            if (step == 0)
            {
                thing = baseThing;
                effectivePhase = 0;
            }
            else if (wg.Phases >= 4)
            {
                thing = wg;
                effectivePhase = step switch
                {
                    1 => 1,
                    2 => wg.Phases / 2,
                    _ => (wg.Phases * 3) / 4
                };
            }
            else if (wg.Phases >= 2)
            {
                if (step == 2)
                {
                    thing = baseThing;
                    effectivePhase = 0;
                }
                else
                {
                    thing = wg;
                    effectivePhase = step == 1 ? 0 : 1;
                }
            }
            else
            {
                thing = wg;
                effectivePhase = 0;
            }
        }
        else if (baseThing.Phases == 3)
        {
            // Outfits clássicos 8.60 / OTSP (3 fases: 0 = parado, 1 = passo A, 2 = passo B)
            var step = ((phase % 4) + 4) % 4;
            effectivePhase = step switch { 1 => 1, 3 => 2, _ => 0 };
        }
        else if (baseThing.Phases == 2)
        {
            var step = ((phase % 4) + 4) % 4;
            effectivePhase = (step & 1);
        }

        width = thing.Width * SpriteTileSize;
        height = thing.Height * SpriteTileSize;
        rgba = new byte[width * height * 4];
        var any = false;

        // Camada base (y=0) + addons opcionais (bit 1 -> y=1, bit 2 -> y=2)
        var maxY = Math.Min((int)thing.PatternY, 3);
        for (var ySlot = 0; ySlot < maxY; ySlot++)
        {
            if (ySlot == 1 && (addonMask & 1) == 0)
                continue;
            if (ySlot == 2 && (addonMask & 2) == 0)
                continue;

            for (var h = 0; h < thing.Height; h++)
            {
                for (var w = 0; w < thing.Width; w++)
                {
                    var baseSid = thing.GetSpriteId(w, h, layer: 0, tibiaDirection, ySlot, z: 0, effectivePhase);
                    var baseTile = DecodeSprite32(baseSid);
                    if (baseTile is null)
                        continue;

                    byte[]? maskTile = null;
                    if (thing.Layers >= 2 && (headColor.HasValue || primaryColor.HasValue || secondaryColor.HasValue || detailColor.HasValue))
                    {
                        var maskSid = thing.GetSpriteId(w, h, layer: 1, tibiaDirection, ySlot, z: 0, effectivePhase);
                        maskTile = DecodeSprite32(maskSid);
                    }

                    var dx = (thing.Width - 1 - w) * SpriteTileSize;
                    var dy = (thing.Height - 1 - h) * SpriteTileSize;

                    for (var py = 0; py < SpriteTileSize; py++)
                    {
                        for (var px = 0; px < SpriteTileSize; px++)
                        {
                            var si = (py * SpriteTileSize + px) * 4;
                            if (baseTile[si + 3] == 0)
                                continue;

                            var r = baseTile[si];
                            var g = baseTile[si + 1];
                            var b = baseTile[si + 2];

                            if (maskTile is not null && maskTile[si + 3] > 0)
                            {
                                var mr = maskTile[si];
                                var mg = maskTile[si + 1];
                                var mb = maskTile[si + 2];

                                (byte R, byte G, byte B)? target = null;
                                if (mr > 160 && mg > 160 && mb < 90)
                                    target = headColor;
                                else if (mr > 160 && mg < 90 && mb < 90)
                                    target = primaryColor;
                                else if (mr < 90 && mg > 160 && mb < 90)
                                    target = secondaryColor;
                                else if (mr < 90 && mg < 90 && mb > 160)
                                    target = detailColor;

                                if (target is { } tc)
                                {
                                    r = (byte)((r * tc.R) / 255);
                                    g = (byte)((g * tc.G) / 255);
                                    b = (byte)((b * tc.B) / 255);
                                }
                            }

                            var di = ((dy + py) * width + (dx + px)) * 4;
                            rgba[di] = r;
                            rgba[di + 1] = g;
                            rgba[di + 2] = b;
                            rgba[di + 3] = 255;
                            any = true;
                        }
                    }
                }
            }
        }

        return any;
    }

    private bool ComposeThingBasic(
        OtspThingType thing,
        out int width,
        out int height,
        out byte[] rgba,
        int phase,
        int patternX,
        int patternY,
        int patternZ)
    {
        width = thing.Width * SpriteTileSize;
        height = thing.Height * SpriteTileSize;
        rgba = new byte[width * height * 4];
        var any = false;

        for (var h = 0; h < thing.Height; h++)
        {
            for (var w = 0; w < thing.Width; w++)
            {
                var sid = thing.GetSpriteId(w, h, layer: 0, patternX, patternY, patternZ, phase);
                var tile = DecodeSprite32(sid);
                if (tile is null)
                    continue;

                var dx = (thing.Width - 1 - w) * SpriteTileSize;
                var dy = (thing.Height - 1 - h) * SpriteTileSize;

                for (var py = 0; py < SpriteTileSize; py++)
                {
                    var rowDst = ((dy + py) * width + dx) * 4;
                    var rowSrc = py * SpriteTileSize * 4;
                    for (var px = 0; px < SpriteTileSize; px++)
                    {
                        var si = rowSrc + px * 4;
                        if (tile[si + 3] == 0)
                            continue;

                        var di = rowDst + px * 4;
                        rgba[di] = tile[si];
                        rgba[di + 1] = tile[si + 1];
                        rgba[di + 2] = tile[si + 2];
                        rgba[di + 3] = 255;
                        any = true;
                    }
                }
            }
        }

        return any;
    }

    public static (int X, int Y, int W, int H) ComputeOpaqueBounds(byte[] rgba, int width, int height)
    {
        var minX = width;
        var minY = height;
        var maxX = -1;
        var maxY = -1;

        for (var y = 0; y < height; y++)
        {
            var row = y * width * 4;
            for (var x = 0; x < width; x++)
            {
                if (rgba[row + x * 4 + 3] > 0)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }

        if (maxX < minX || maxY < minY)
            return (0, 0, 0, 0);

        return (minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    public void Dispose()
    {
        _sprHandle?.Dispose();
    }
}
