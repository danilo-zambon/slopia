using System.Collections.Concurrent;
using Microsoft.Win32.SafeHandles;

namespace Slopia.Client.Sprites;

public sealed class SpriteThingType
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
    public SpriteThingType? WalkGroup { get; init; }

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
/// Leitor Zero-LOH multiplataforma dos pacotes existentes em PixelArt/ e data/sprites/otsp/
/// para terrenos, paredes, objetos, itens, Paperdoll 4-canais, NPCs e monstros.
/// Por regra arquitetural estrita, NÃO expõe composição de efeitos mágicos de skills (que são 100% procedurais).
/// </summary>
public sealed class SpritePackLoader : IDisposable
{
    public const int SpriteTileSize = 32;

    private static readonly Lazy<SpritePackLoader?> DefaultPackLazy = new(TryLoadDefaultInternal, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<SpritePackLoader?> PixelArtPackLazy = new(TryLoadPixelArtInternal, LazyThreadSafetyMode.ExecutionAndPublication);

    public static SpritePackLoader? FallbackOtsp => DefaultPackLazy.Value;
    public static SpritePackLoader? LocalPixelArt => PixelArtPackLazy.Value;
    public static SpritePackLoader? Preferred => LocalPixelArt ?? FallbackOtsp;

    public int ItemCount { get; }
    public int OutfitCount { get; }
    public uint SpriteCount { get; }
    public bool IsExtended { get; }

    private readonly Dictionary<int, SpriteThingType> _items;
    private readonly Dictionary<int, SpriteThingType> _outfits;
    private readonly byte[]? _sprBytes;
    private readonly SafeFileHandle? _sprHandle;
    private readonly long _sprLength;
    private readonly ConcurrentDictionary<uint, byte[]?> _spriteCache = new();

    private SpritePackLoader(
        int itemCount,
        int outfitCount,
        uint spriteCount,
        bool isExtended,
        Dictionary<int, SpriteThingType> items,
        Dictionary<int, SpriteThingType> outfits,
        byte[]? sprBytes,
        SafeFileHandle? sprHandle,
        long sprLength)
    {
        ItemCount = itemCount;
        OutfitCount = outfitCount;
        SpriteCount = spriteCount;
        IsExtended = isExtended;
        _items = items;
        _outfits = outfits;
        _sprBytes = sprBytes;
        _sprHandle = sprHandle;
        _sprLength = sprLength;
    }

    public static (string DatPath, string SprPath)? ResolvePixelArtPackFiles()
    {
        string[] preferredSubdirs =
        [
            Path.Combine("PixelArt", "Clientes", "tibia1000", "tibia1000"),
            Path.Combine("PixelArt", "Clientes", "CaterOT Client_10v3"),
            Path.Combine("PixelArt", "Clientes", "Cliente 10x"),
            Path.Combine("PixelArt", "Clientes", "tibia 8.6"),
            "PixelArt"
        ];

        foreach (var startRoot in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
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

    public static string? ResolveFallbackOtspDirectory()
    {
        string[] candidates =
        [
            Path.Combine("data", "sprites", "otsp"),
            Path.Combine("arquivos", "data", "sprites", "otsp")
        ];

        foreach (var startRoot in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            if (string.IsNullOrWhiteSpace(startRoot))
                continue;

            var dir = new DirectoryInfo(startRoot);
            for (var depth = 0; depth < 7 && dir is not null; depth++, dir = dir.Parent)
            {
                foreach (var rel in candidates)
                {
                    var full = Path.Combine(dir.FullName, rel);
                    if (File.Exists(Path.Combine(full, "otsp.dat")) && File.Exists(Path.Combine(full, "otsp.spr")))
                        return full;
                }
            }
        }

        return null;
    }

    private static SpritePackLoader? TryLoadPixelArtInternal()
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

    private static SpritePackLoader? TryLoadDefaultInternal()
    {
        var dir = ResolveFallbackOtspDirectory();
        if (dir is null)
            return null;

        try
        {
            return Load(Path.Combine(dir, "otsp.dat"), Path.Combine(dir, "otsp.spr"));
        }
        catch
        {
            return null;
        }
    }

    public static SpritePackLoader Load(string datPath, string sprPath)
    {
        var datBytes = File.ReadAllBytes(datPath);
        var sprInfo = new FileInfo(sprPath);
        var sprLen = sprInfo.Length;

        byte[]? sprBytes = null;
        SafeFileHandle? sprHandle = null;
        Span<byte> header = stackalloc byte[8];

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

        if (TryParseDat(datBytes, isExtended: true, hasFrameGroups: true, hasFrameDurations: true, out var parsed) ||
            TryParseDat(datBytes, isExtended: true, hasFrameGroups: false, hasFrameDurations: false, out parsed) ||
            TryParseDat(datBytes, isExtended: false, hasFrameGroups: false, hasFrameDurations: false, out parsed))
        {
            var sprCount = parsed.IsExtended
                ? BitConverter.ToUInt32(header.Slice(4, 4))
                : BitConverter.ToUInt16(header.Slice(4, 2));

            return new SpritePackLoader(
                parsed.ItemCount,
                parsed.OutfitCount,
                sprCount,
                parsed.IsExtended,
                parsed.Items,
                parsed.Outfits,
                sprBytes,
                sprHandle,
                sprLen);
        }

        sprHandle?.Dispose();
        throw new InvalidDataException($"Formato .dat não reconhecido: {datPath}");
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

        width = thing.Width * SpriteTileSize;
        height = thing.Height * SpriteTileSize;
        rgba = new byte[width * height * 4];
        var any = false;

        for (var h = 0; h < thing.Height; h++)
        {
            for (var w = 0; w < thing.Width; w++)
            {
                var sid = thing.GetSpriteId(w, h, layer: 0, patternX, patternY, z: 0, phase);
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

    public bool TryComposeOutfit(int outfitId, int tibiaDirection, int phase, out int width, out int height, out byte[] rgba)
    {
        if (!_outfits.TryGetValue(outfitId, out var baseThing))
        {
            width = 0;
            height = 0;
            rgba = [];
            return false;
        }

        var thing = baseThing;
        var effectivePhase = phase;
        if (baseThing.WalkGroup is { Phases: > 0 } wg && ((phase % 4) != 0))
        {
            thing = wg;
            effectivePhase = phase % wg.Phases;
        }

        width = thing.Width * SpriteTileSize;
        height = thing.Height * SpriteTileSize;
        rgba = new byte[width * height * 4];
        var any = false;

        for (var h = 0; h < thing.Height; h++)
        {
            for (var w = 0; w < thing.Width; w++)
            {
                var sid = thing.GetSpriteId(w, h, layer: 0, tibiaDirection, y: 0, z: 0, effectivePhase);
                var tile = DecodeSprite32(sid);
                if (tile is null)
                    continue;

                var dx = (thing.Width - 1 - w) * SpriteTileSize;
                var dy = (thing.Height - 1 - h) * SpriteTileSize;

                for (var py = 0; py < SpriteTileSize; py++)
                {
                    for (var px = 0; px < SpriteTileSize; px++)
                    {
                        var si = (py * SpriteTileSize + px) * 4;
                        if (tile[si + 3] == 0)
                            continue;

                        var di = ((dy + py) * width + (dx + px)) * 4;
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

        Span<byte> head5 = stackalloc byte[5];
        if (RandomAccess.Read(_sprHandle!, head5, offset) < 5)
            return null;
        var size = BitConverter.ToUInt16(head5.Slice(3, 2));
        if (size == 0)
            return null;
        var maxRead = (int)Math.Min(size, _sprLength - (offset + 5));
        if (maxRead <= 0)
            return null;
        Span<byte> rle = maxRead <= 4096 ? stackalloc byte[maxRead] : new byte[maxRead];
        var read = RandomAccess.Read(_sprHandle!, rle, offset + 5);
        return DecodeRlePixels(rle[..read]);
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
            var colored = BitConverter.ToUInt16(rle.Slice(pos + 2, 2));
            pos += 4;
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

    private readonly record struct ParsedDatResult(
        int ItemCount,
        int OutfitCount,
        bool IsExtended,
        Dictionary<int, SpriteThingType> Items,
        Dictionary<int, SpriteThingType> Outfits);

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

            _ = br.ReadUInt32(); // datSignature
            var itemCount = br.ReadUInt16();
            var outfitCount = br.ReadUInt16();
            var effectCount = br.ReadUInt16();
            var missileCount = br.ReadUInt16();

            var items = new Dictionary<int, SpriteThingType>(itemCount);
            for (var id = 100; id <= itemCount; id++)
                items[id] = ReadThing(br, id, isOutfit: false, isExtended, hasFrameGroups: false, hasFrameDurations);

            var outfits = new Dictionary<int, SpriteThingType>(outfitCount);
            for (var id = 1; id <= outfitCount; id++)
                outfits[id] = ReadThing(br, id, isOutfit: true, isExtended, hasFrameGroups, hasFrameDurations);

            // Avança o cursor sobre effects e missiles apenas para validar EOF do .dat, sem armazená-los (VFX são procedurais!)
            for (var id = 1; id <= effectCount; id++)
                _ = ReadThing(br, id, isOutfit: false, isExtended, hasFrameGroups: false, hasFrameDurations);
            for (var id = 1; id <= missileCount; id++)
                _ = ReadThing(br, id, isOutfit: false, isExtended, hasFrameGroups: false, hasFrameDurations);

            if (ms.Position != datBytes.Length)
                return false;

            result = new ParsedDatResult(itemCount, outfitCount, isExtended, items, outfits);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static SpriteThingType ReadThing(
        BinaryReader br,
        int id,
        bool isOutfit,
        bool isExtended,
        bool hasFrameGroups,
        bool hasFrameDurations)
    {
        while (true)
        {
            var attr = br.ReadByte();
            if (attr == 0xFF)
                break;

            if (isExtended)
            {
                switch (attr)
                {
                    case 0x00:
                    case 0x08:
                    case 0x09:
                    case 0x1A:
                    case 0x1D:
                    case 0x1E:
                    case 0x21:
                    case 0x23:
                        _ = br.ReadUInt16();
                        break;
                    case 0x16:
                    case 0x19:
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        break;
                    case 0x22:
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        var len10 = br.ReadUInt16();
                        if (len10 > 0) _ = br.ReadBytes(len10);
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        break;
                }
            }
            else
            {
                switch (attr)
                {
                    case 0x00:
                    case 0x08:
                    case 0x09:
                    case 0x19:
                    case 0x1C:
                    case 0x1D:
                    case 0x20:
                        _ = br.ReadUInt16();
                        break;
                    case 0x15:
                    case 0x18:
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        break;
                    case 0x21:
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        var len8 = br.ReadUInt16();
                        if (len8 > 0) _ = br.ReadBytes(len8);
                        _ = br.ReadUInt16();
                        _ = br.ReadUInt16();
                        break;
                }
            }
        }

        if (isOutfit && hasFrameGroups)
        {
            var groupCount = br.ReadByte();
            SpriteThingType? idle = null;
            SpriteThingType? walk = null;
            for (var g = 0; g < groupCount; g++)
            {
                var gt = br.ReadByte();
                var grp = ReadSingleGroup(br, id, isExtended, hasFrameDurations);
                if (gt == 0 || idle is null) idle ??= grp;
                if (gt == 1) walk = grp;
            }

            var primary = idle ?? walk!;
            return walk is not null && !ReferenceEquals(primary, walk)
                ? new SpriteThingType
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
                    WalkGroup = walk
                }
                : primary;
        }

        return ReadSingleGroup(br, id, isExtended, hasFrameDurations);
    }

    private static SpriteThingType ReadSingleGroup(BinaryReader br, int id, bool isExtended, bool hasFrameDurations)
    {
        var w = br.ReadByte();
        var h = br.ReadByte();
        if (w > 1 || h > 1) _ = br.ReadByte();

        var layers = br.ReadByte();
        var px = br.ReadByte();
        var py = br.ReadByte();
        var pz = br.ReadByte();
        var phases = br.ReadByte();

        if (hasFrameDurations && phases > 1)
        {
            _ = br.ReadByte();
            _ = br.ReadInt32();
            _ = br.ReadSByte();
            for (var k = 0; k < phases; k++)
            {
                _ = br.ReadUInt32();
                _ = br.ReadUInt32();
            }
        }

        var total = w * h * layers * px * py * pz * phases;
        if (total < 0 || total > 16384)
            throw new InvalidDataException("Contagem de sprites inválida.");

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

        return new SpriteThingType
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

    public void Dispose() => _sprHandle?.Dispose();
}
