using System.Buffers.Binary;
using Microsoft.Xna.Framework.Audio;
using Slopia.Contracts;

namespace Slopia.Client.Audio;

public enum ProceduralSfxArchetype : byte
{
    FootstepStone = 0,
    MeleeHit = 1,
    ParryClang = 2,
    AstralBeam = 3,
    FlameWave = 4,
    DomainHum = 5,
    LevelUpFanfare = 6,
    BossTelegraphAlarm = 7,
    GiantBell = 8,
    GravityCrush = 9,
    OrganicSpore = 10,
    DragonRoar = 11,
    RouletteTick = 12,
    PuppetWhisper = 13,
    ChainsSentence = 14,
    BlackHoleRumble = 15,
    CelestialChoir = 16,
    TimeStopTick = 17,
    TimeRewind = 18,
    BigBangBoom = 19
}

public readonly record struct SpatialAudioMix(float Volume, float Pan, bool IsMuted);

/// <summary>
/// Sintetizador de áudio 100% procedural e determinístico (PCM 16-bit 44.1 kHz Mono + cabeçalho RIFF/WAVE):
/// - Zero arquivos de som copiados ou extraídos do Tibia ou de animes;
/// - Atenuação espacial 2D por distância Chebyshev em sqm + panorama estéreo Esquerda/Direita + silenciamento entre andares Z.
/// </summary>
public static class ProceduralSfxSynthesizer
{
    public const int SampleRate = 44100;

    public static SpatialAudioMix ComputeSpatialMix(TileCoord listener, TileCoord source, int maxAudibleSqm = 12)
    {
        if (!listener.IsSameFloor(source))
            return new SpatialAudioMix(0f, 0f, IsMuted: true);

        var dist = listener.ChebyshevDistance2D(source);
        if (dist > maxAudibleSqm)
            return new SpatialAudioMix(0f, 0f, IsMuted: true);

        var normalizedDist = (float)dist / Math.Max(1, maxAudibleSqm);
        var volume = Math.Clamp(1.0f - (normalizedDist * normalizedDist * 0.88f), 0.05f, 1.0f);
        var dx = source.X - listener.X;
        var pan = Math.Clamp(dx / 8.0f, -0.85f, 0.85f);

        return new SpatialAudioMix(volume, pan, IsMuted: false);
    }

    public static short[] SynthesizePcm16(ProceduralSfxArchetype archetype, int seed = 1337)
    {
        var durationSeconds = archetype switch
        {
            ProceduralSfxArchetype.FootstepStone => 0.075,
            ProceduralSfxArchetype.MeleeHit => 0.14,
            ProceduralSfxArchetype.ParryClang => 0.24,
            ProceduralSfxArchetype.AstralBeam => 0.30,
            ProceduralSfxArchetype.FlameWave => 0.34,
            ProceduralSfxArchetype.DomainHum => 0.55,
            ProceduralSfxArchetype.LevelUpFanfare => 0.48,
            ProceduralSfxArchetype.BossTelegraphAlarm => 0.38,
            ProceduralSfxArchetype.GiantBell => 0.72,
            ProceduralSfxArchetype.GravityCrush => 0.55,
            ProceduralSfxArchetype.OrganicSpore => 0.42,
            ProceduralSfxArchetype.DragonRoar => 0.62,
            ProceduralSfxArchetype.RouletteTick => 0.32,
            ProceduralSfxArchetype.PuppetWhisper => 0.48,
            ProceduralSfxArchetype.ChainsSentence => 0.52,
            ProceduralSfxArchetype.BlackHoleRumble => 0.68,
            ProceduralSfxArchetype.CelestialChoir => 0.75,
            ProceduralSfxArchetype.TimeStopTick => 0.50,
            ProceduralSfxArchetype.TimeRewind => 0.52,
            ProceduralSfxArchetype.BigBangBoom => 0.90,
            _ => 0.15
        };

        var sampleCount = Math.Max(64, (int)(SampleRate * durationSeconds));
        var buffer = new short[sampleCount];
        var state = (uint)(seed ^ ((int)archetype * 2654435761u));
        if (state == 0)
            state = 0x9E3779B9u;

        var phaseA = 0.0;
        var phaseB = 0.0;

        for (var i = 0; i < sampleCount; i++)
        {
            var t = (double)i / SampleRate;
            var progress = (double)i / sampleCount;

            // XorShift32 determinístico para ruído de percussão/vento/chama
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            var noise = ((state & 0xFFFF) / 32767.5) - 1.0;

            double sample = archetype switch
            {
                ProceduralSfxArchetype.FootstepStone =>
                    (noise * 0.65 + Math.Sin(2.0 * Math.PI * 135.0 * t) * 0.35) * Math.Exp(-progress * 9.5),

                ProceduralSfxArchetype.MeleeHit =>
                    (noise * 0.55 + Math.Sin(2.0 * Math.PI * (220.0 - 130.0 * progress) * t) * 0.65) * Math.Exp(-progress * 6.2),

                ProceduralSfxArchetype.ParryClang =>
                    (Math.Sin(2.0 * Math.PI * 1180.0 * t) * 0.55 +
                     Math.Sin(2.0 * Math.PI * 1765.0 * t) * 0.35 +
                     Math.Sin(2.0 * Math.PI * 2610.0 * t) * 0.20) * Math.Exp(-progress * 5.0),

                ProceduralSfxArchetype.AstralBeam =>
                    StepSweep(ref phaseA, ref phaseB, 780.0 - 360.0 * progress, 1560.0 - 680.0 * progress, progress),

                ProceduralSfxArchetype.FlameWave =>
                    (noise * 0.72 + Math.Sin(2.0 * Math.PI * (140.0 + 40.0 * Math.Sin(18.0 * t)) * t) * 0.38)
                    * Math.Sin(Math.PI * Math.Pow(progress, 0.65)),

                ProceduralSfxArchetype.DomainHum =>
                    (Math.Sin(2.0 * Math.PI * 68.0 * t) * 0.60 +
                     Math.Sin(2.0 * Math.PI * 102.0 * t) * 0.30 +
                     Math.Sin(2.0 * Math.PI * 136.5 * t) * 0.20)
                    * Math.Sin(Math.PI * progress),

                ProceduralSfxArchetype.LevelUpFanfare =>
                    SynthesizeArpeggio(t, progress),

                ProceduralSfxArchetype.BossTelegraphAlarm =>
                    Math.Sign(Math.Sin(2.0 * Math.PI * (progress < 0.5 ? 520.0 : 390.0) * t)) * 0.48 * (1.0 - progress * 0.35),

                ProceduralSfxArchetype.GiantBell =>
                    (Math.Sin(2.0 * Math.PI * 110.0 * t) * 0.55 + Math.Sin(2.0 * Math.PI * 220.5 * t) * 0.30 + Math.Sin(2.0 * Math.PI * 331.2 * t) * 0.15) * Math.Exp(-progress * 3.2),

                ProceduralSfxArchetype.GravityCrush =>
                    (Math.Sin(2.0 * Math.PI * (54.0 + 18.0 * (1.0 - progress)) * t) * 0.72 + noise * 0.28 * Math.Exp(-progress * 5.0)) * Math.Sin(Math.PI * Math.Pow(progress, 0.5)),

                ProceduralSfxArchetype.OrganicSpore =>
                    (noise * 0.55 * Math.Sin(40.0 * t) + Math.Sin(2.0 * Math.PI * (95.0 + 30.0 * Math.Sin(12.0 * t)) * t) * 0.45) * Math.Exp(-progress * 2.8),

                ProceduralSfxArchetype.DragonRoar =>
                    (Math.Sin(2.0 * Math.PI * (185.0 - 95.0 * progress) * t) * 0.58 + noise * 0.48) * Math.Sin(Math.PI * Math.Pow(progress, 0.6)),

                ProceduralSfxArchetype.RouletteTick =>
                    Math.Sin(2.0 * Math.PI * 1450.0 * t) * (Math.Sin(2.0 * Math.PI * (24.0 - 16.0 * progress) * t) > 0.7 ? 0.85 : 0.05) * (1.0 - progress * 0.3),

                ProceduralSfxArchetype.PuppetWhisper =>
                    (noise * 0.40 * Math.Sin(22.0 * t) + Math.Sin(2.0 * Math.PI * 290.0 * t) * 0.25 + Math.Sin(2.0 * Math.PI * 435.0 * t) * 0.25) * Math.Sin(Math.PI * progress),

                ProceduralSfxArchetype.ChainsSentence =>
                    (Math.Sin(2.0 * Math.PI * 980.0 * t) * 0.35 + Math.Sin(2.0 * Math.PI * 1470.0 * t) * 0.25 + Math.Sin(2.0 * Math.PI * 115.0 * t) * 0.45) * Math.Exp(-progress * 3.0),

                ProceduralSfxArchetype.BlackHoleRumble =>
                    (Math.Sin(2.0 * Math.PI * 44.0 * t) * 0.75 + Math.Sin(2.0 * Math.PI * 88.0 * t) * 0.25 + noise * 0.20) * Math.Sin(Math.PI * Math.Pow(progress, 0.55)),

                ProceduralSfxArchetype.CelestialChoir =>
                    (Math.Sin(2.0 * Math.PI * 261.63 * t) * 0.35 + Math.Sin(2.0 * Math.PI * 329.63 * t) * 0.30 + Math.Sin(2.0 * Math.PI * 392.0 * t) * 0.25 + Math.Sin(2.0 * Math.PI * 523.25 * t) * 0.20) * Math.Sin(Math.PI * progress),

                ProceduralSfxArchetype.TimeStopTick =>
                    (progress < 0.25 ? Math.Sin(2.0 * Math.PI * (640.0 - 480.0 * progress * 4.0) * t) * 0.75 : Math.Sin(2.0 * Math.PI * 180.0 * t) * Math.Exp(-((progress - 0.5) * (progress - 0.5)) * 90.0)),

                ProceduralSfxArchetype.TimeRewind =>
                    StepSweep(ref phaseA, ref phaseB, 240.0 + 780.0 * progress, 480.0 + 1120.0 * progress, 1.0 - progress),

                ProceduralSfxArchetype.BigBangBoom =>
                    progress < 0.22
                        ? 0.0 // Silêncio absoluto antes do colapso!
                        : (Math.Sin(2.0 * Math.PI * (75.0 - 38.0 * progress) * t) * 0.75 + noise * 0.55) * Math.Exp(-(progress - 0.22) * 3.0),

                _ => Math.Sin(2.0 * Math.PI * 440.0 * t) * (1.0 - progress)
            };

            var clamped = Math.Clamp(sample * 0.75, -1.0, 1.0);
            buffer[i] = (short)Math.Round(clamped * short.MaxValue);
        }

        return buffer;
    }

    public static byte[] EncodeRiffWaveBytes(ReadOnlySpan<short> pcm16Mono)
    {
        var dataByteLen = pcm16Mono.Length * sizeof(short);
        var wav = new byte[44 + dataByteLen];
        var span = wav.AsSpan();

        "RIFF"u8.CopyTo(span[..4]);
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(4, 4), 36 + dataByteLen);
        "WAVE"u8.CopyTo(span.Slice(8, 4));
        "fmt "u8.CopyTo(span.Slice(12, 4));
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(16, 4), 16); // PCM chunk size
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(20, 2), 1);  // AudioFormat = 1 (PCM)
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(22, 2), 1);  // NumChannels = 1 (Mono)
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(24, 4), SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(28, 4), SampleRate * sizeof(short));
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(32, 2), sizeof(short));
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(34, 2), 16); // BitsPerSample = 16
        "data"u8.CopyTo(span.Slice(36, 4));
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(40, 4), dataByteLen);

        for (var i = 0; i < pcm16Mono.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(span.Slice(44 + i * 2, 2), pcm16Mono[i]);

        return wav;
    }

    public static SoundEffect CreateMonoGameSoundEffect(ProceduralSfxArchetype archetype, int seed = 1337)
    {
        var pcm = SynthesizePcm16(archetype, seed);
        var rawBytes = new byte[pcm.Length * sizeof(short)];
        for (var i = 0; i < pcm.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(rawBytes.AsSpan(i * 2, 2), pcm[i]);

        return new SoundEffect(rawBytes, SampleRate, AudioChannels.Mono);
    }

    /// <summary>
    /// Sintetiza o som procedural exclusivo de uma skill combinando arquétipo primário + camada secundária + pitch em semitons (100% orientado a dados).
    /// </summary>
    public static short[] SynthesizeSkillSoundPcm16(SkillSoundSpec spec)
    {
        var basePcm = SynthesizePcm16(MapSkillSfx(spec.PrimarySfx), spec.Seed);
        var pitchFactor = Math.Pow(2.0, Math.Clamp((int)spec.PitchSemitones, -12, 12) / 12.0);
        var outLen = Math.Max(64, (int)Math.Round(basePcm.Length / pitchFactor));
        var mixed = new short[outLen];

        short[]? layerPcm = spec.LayerSfx.HasValue
            ? SynthesizePcm16(MapSkillSfx(spec.LayerSfx.Value), spec.Seed ^ 0x5A5A)
            : null;

        for (var i = 0; i < outLen; i++)
        {
            var srcIdx = Math.Min(basePcm.Length - 1, (int)(i * pitchFactor));
            int val = basePcm[srcIdx];
            if (layerPcm is not null && srcIdx < layerPcm.Length)
                val = (int)Math.Round((val * 0.68) + (layerPcm[srcIdx] * 0.45));

            mixed[i] = (short)Math.Clamp(val, short.MinValue, short.MaxValue);
        }

        return mixed;
    }

    private static ProceduralSfxArchetype MapSkillSfx(ProceduralSkillSfxKind kind) => kind switch
    {
        ProceduralSkillSfxKind.MeleeImpact or ProceduralSkillSfxKind.BloodSlash => ProceduralSfxArchetype.MeleeHit,
        ProceduralSkillSfxKind.ParryClang or ProceduralSkillSfxKind.CrystalShatter => ProceduralSfxArchetype.ParryClang,
        ProceduralSkillSfxKind.AstralBeam or ProceduralSkillSfxKind.LightningSnap => ProceduralSfxArchetype.AstralBeam,
        ProceduralSkillSfxKind.FlameWave or ProceduralSkillSfxKind.ShadowWhisper => ProceduralSfxArchetype.FlameWave,
        ProceduralSkillSfxKind.DomainHum or ProceduralSkillSfxKind.GravityPulse => ProceduralSfxArchetype.DomainHum,
        ProceduralSkillSfxKind.ChronoChime => ProceduralSfxArchetype.LevelUpFanfare,
        ProceduralSkillSfxKind.RunicBell => ProceduralSfxArchetype.BossTelegraphAlarm,
        ProceduralSkillSfxKind.GiantBell => ProceduralSfxArchetype.GiantBell,
        ProceduralSkillSfxKind.GravityCrush => ProceduralSfxArchetype.GravityCrush,
        ProceduralSkillSfxKind.OrganicSpore => ProceduralSfxArchetype.OrganicSpore,
        ProceduralSkillSfxKind.DragonRoar => ProceduralSfxArchetype.DragonRoar,
        ProceduralSkillSfxKind.RouletteTick => ProceduralSfxArchetype.RouletteTick,
        ProceduralSkillSfxKind.PuppetWhisper => ProceduralSfxArchetype.PuppetWhisper,
        ProceduralSkillSfxKind.ChainsSentence => ProceduralSfxArchetype.ChainsSentence,
        ProceduralSkillSfxKind.BlackHoleRumble => ProceduralSfxArchetype.BlackHoleRumble,
        ProceduralSkillSfxKind.CelestialChoir => ProceduralSfxArchetype.CelestialChoir,
        ProceduralSkillSfxKind.TimeStopTick => ProceduralSfxArchetype.TimeStopTick,
        ProceduralSkillSfxKind.TimeRewind => ProceduralSfxArchetype.TimeRewind,
        ProceduralSkillSfxKind.BigBangBoom => ProceduralSfxArchetype.BigBangBoom,
        _ => ProceduralSfxArchetype.AstralBeam
    };

    private static double StepSweep(ref double phaseA, ref double phaseB, double freqA, double freqB, double progress)
    {
        phaseA += (2.0 * Math.PI * freqA) / SampleRate;
        phaseB += (2.0 * Math.PI * freqB) / SampleRate;
        var env = (1.0 - progress) * Math.Min(1.0, progress * 14.0);
        return (Math.Sin(phaseA) * 0.65 + Math.Sin(phaseB) * 0.35) * env;
    }

    private static double SynthesizeArpeggio(double t, double progress)
    {
        // Tríade ascendente original: Dó5 -> Mi5 -> Sol5 -> Dó6
        var freq = progress switch
        {
            < 0.22 => 523.25,
            < 0.44 => 659.25,
            < 0.68 => 783.99,
            _ => 1046.50
        };
        var env = Math.Exp(-Math.Max(0.0, progress - 0.68) * 5.0);
        return (Math.Sin(2.0 * Math.PI * freq * t) * 0.65 + Math.Sin(4.0 * Math.PI * freq * t) * 0.25) * env;
    }
}
