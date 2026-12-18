using System.Collections.Concurrent;

namespace Slopia.Core.Sprites;

/// <summary>
/// Metadados de um objeto ("Thing") lido de um arquivo OpenTibia .dat (Protocolo 10.41 / extended).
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
/// Leitor binário 100% gerenciado e multiplataforma (Windows/Linux) do OpenTibia Sprite Pack (CC-BY-4.0):
/// - Lê <c>otsp.dat</c> (Protocolo 10.41, extended=true) e <c>otsp.spr</c> (RLE 24-bit RGB com key magenta)
/// - Decodifica tiles 32×32 em RGBA 32-bit com cache thread-safe
/// - Compõe itens multi-tile (1×1, 2×2), efeitos animados, projéteis e outfits 4-direcionais com
///   recoloração autêntica de 4 canais via Layer 1 (Head/Primary/Secondary/Detail) + Addons!
/// </summary>
public sealed class OtspSpritePack
{
    public const int SpriteTileSize = 32;

    private static readonly Lazy<OtspSpritePack?> DefaultInstance = new(TryLoadDefaultInternal, LazyThreadSafetyMode.ExecutionAndPublication);

    public static OtspSpritePack? Default => DefaultInstance.Value;

    public uint DatSignature { get; }
    public uint SprSignature { get; }
    public int ItemCount { get; }
    public int OutfitCount { get; }
    public int EffectCount { get; }
    public int MissileCount { get; }
    public uint SpriteCount { get; }

    private readonly Dictionary<int, OtspThingType> _items;
    private readonly Dictionary<int, OtspThingType> _outfits;
    private readonly Dictionary<int, OtspThingType> _effects;
    private readonly Dictionary<int, OtspThingType> _missiles;
    private readonly byte[] _sprBytes;
    private readonly ConcurrentDictionary<uint, byte[]?> _spriteCache = new();

    private OtspSpritePack(
        uint datSignature,
        uint sprSignature,
        int itemCount,
        int outfitCount,
        int effectCount,
        int missileCount,
        uint spriteCount,
        Dictionary<int, OtspThingType> items,
        Dictionary<int, OtspThingType> outfits,
        Dictionary<int, OtspThingType> effects,
        Dictionary<int, OtspThingType> missiles,
        byte[] sprBytes)
    {
        DatSignature = datSignature;
        SprSignature = sprSignature;
        ItemCount = itemCount;
        OutfitCount = outfitCount;
        EffectCount = effectCount;
        MissileCount = missileCount;
        SpriteCount = spriteCount;
        _items = items;
        _outfits = outfits;
        _effects = effects;
        _missiles = missiles;
        _sprBytes = sprBytes;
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

    public static OtspSpritePack LoadFromDirectory(string directory)
    {
        var datPath = Path.Combine(directory, "otsp.dat");
        var sprPath = Path.Combine(directory, "otsp.spr");
        return Load(datPath, sprPath);
    }

    public static OtspSpritePack Load(string datPath, string sprPath)
    {
        var datBytes = File.ReadAllBytes(datPath);
        var sprBytes = File.ReadAllBytes(sprPath);

        using var ms = new MemoryStream(datBytes, writable: false);
        using var br = new BinaryReader(ms);

        var datSig = br.ReadUInt32();
        var itemCount = br.ReadUInt16();
        var outfitCount = br.ReadUInt16();
        var effectCount = br.ReadUInt16();
        var missileCount = br.ReadUInt16();

        var items = new Dictionary<int, OtspThingType>(itemCount);
        for (var id = 100; id <= itemCount; id++)
            items[id] = ReadThing(br, id);

        var outfits = new Dictionary<int, OtspThingType>(outfitCount);
        for (var id = 1; id <= outfitCount; id++)
            outfits[id] = ReadThing(br, id);

        var effects = new Dictionary<int, OtspThingType>(effectCount);
        for (var id = 1; id <= effectCount; id++)
            effects[id] = ReadThing(br, id);

        var missiles = new Dictionary<int, OtspThingType>(missileCount);
        for (var id = 1; id <= missileCount; id++)
            missiles[id] = ReadThing(br, id);

        var sprSig = BitConverter.ToUInt32(sprBytes, 0);
        var sprCount = BitConverter.ToUInt32(sprBytes, 4);

        return new OtspSpritePack(
            datSig, sprSig,
            itemCount, outfitCount, effectCount, missileCount, sprCount,
            items, outfits, effects, missiles, sprBytes);
    }

    private static OtspThingType ReadThing(BinaryReader br, int id)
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

                case 0x16: // Light (Protocol 10.41)
                case 0x19: // Displacement
                    _ = br.ReadUInt16();
                    _ = br.ReadUInt16();
                    break;

                case 0x22: // Market
                    _ = br.ReadUInt16(); // category
                    _ = br.ReadUInt16(); // tradeAs
                    _ = br.ReadUInt16(); // showAs
                    var nameLen = br.ReadUInt16();
                    if (nameLen > 0)
                        _ = br.ReadBytes(nameLen);
                    _ = br.ReadUInt16(); // restrictVocation
                    _ = br.ReadUInt16(); // requiredLevel
                    break;

                default:
                    // Flags sem payload (0 bytes)
                    break;
            }
        }

        var w = br.ReadByte();
        var h = br.ReadByte();
        if (w > 1 || h > 1)
            _ = br.ReadByte(); // exactSize

        var layers = br.ReadByte();
        var px = br.ReadByte();
        var py = br.ReadByte();
        var pz = br.ReadByte();
        var phases = br.ReadByte();

        var total = w * h * layers * px * py * pz * phases;
        var sprites = new uint[total];
        for (var i = 0; i < total; i++)
            sprites[i] = br.ReadUInt32();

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
    /// Decodifica um tile 32×32 do <c>otsp.spr</c> em RGBA 32-bit (4096 bytes) com cache thread-safe.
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
        var tableOffset = 8 + (int)((spriteId - 1) * 4);
        if (tableOffset + 4 > _sprBytes.Length)
            return null;

        var offset = (int)BitConverter.ToUInt32(_sprBytes, tableOffset);
        if (offset == 0 || offset + 5 > _sprBytes.Length)
            return null;

        var dataSize = BitConverter.ToUInt16(_sprBytes, offset + 3);
        var pos = offset + 5;
        var end = Math.Min(_sprBytes.Length, pos + dataSize);

        var rgba = new byte[SpriteTileSize * SpriteTileSize * 4];
        var pix = 0;
        var hasOpaque = false;

        while (pos + 4 <= end && pix < 1024)
        {
            var transparent = BitConverter.ToUInt16(_sprBytes, pos);
            pos += 2;
            var colored = BitConverter.ToUInt16(_sprBytes, pos);
            pos += 2;

            pix += transparent;
            for (var i = 0; i < colored && pix < 1024 && pos + 3 <= end; i++)
            {
                var bi = pix * 4;
                rgba[bi] = _sprBytes[pos];
                rgba[bi + 1] = _sprBytes[pos + 1];
                rgba[bi + 2] = _sprBytes[pos + 2];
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
    /// Compõe um Outfit 4-direcional do OTSP:
    /// <paramref name="tibiaDirection"/> segue o padrão OpenTibia: 0 = Norte, 1 = Leste, 2 = Sul, 3 = Oeste.
    /// Quando o Outfit possui 2 layers (<c>Layers &gt;= 2</c>), aplica a máscara de cor Tibia nos 4 canais
    /// (Head=Amarelo, Primary=Vermelho, Secondary=Verde, Detail=Azul) e compõe addons quando <paramref name="addonMask"/> &gt; 0.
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
        if (!_outfits.TryGetValue(outfitId, out var thing))
        {
            width = 0;
            height = 0;
            rgba = [];
            return false;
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
                    var baseSid = thing.GetSpriteId(w, h, layer: 0, tibiaDirection, ySlot, z: 0, phase);
                    var baseTile = DecodeSprite32(baseSid);
                    if (baseTile is null)
                        continue;

                    byte[]? maskTile = null;
                    if (thing.Layers >= 2 && (headColor.HasValue || primaryColor.HasValue || secondaryColor.HasValue || detailColor.HasValue))
                    {
                        var maskSid = thing.GetSpriteId(w, h, layer: 1, tibiaDirection, ySlot, z: 0, phase);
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

    /// <summary>
    /// Retorna a caixa delimitadora opaca (minX, minY, width, height) de um buffer RGBA.
    /// Útil para centralizar e escalar criaturas/props perfeitamente na célula de destino.
    /// </summary>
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
}
