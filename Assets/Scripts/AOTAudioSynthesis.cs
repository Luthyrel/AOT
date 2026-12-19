using System.Collections.Generic;
using UnityEngine;

/// <summary>Loads the project audio assets and keeps procedural fallbacks for missing clips.</summary>
public static class AOTAudioSynthesis
{
    static readonly Dictionary<AOTSoundEvent, AudioClip> Clips = new Dictionary<AOTSoundEvent, AudioClip>();
    const int SampleRate = 22050;

    public static AudioClip Get(AOTSoundEvent sound)
    {
        if (Clips.TryGetValue(sound, out AudioClip clip) && clip != null) return clip;
        AudioClip imported = Resources.Load<AudioClip>("AOTAudio/" + sound);
        if (imported != null)
        {
            Clips[sound] = imported;
            return imported;
        }
        clip = Create(sound);
        Clips[sound] = clip;
        return clip;
    }

    static AudioClip Create(AOTSoundEvent sound)
    {
        float duration = Duration(sound);
        int count = Mathf.RoundToInt(SampleRate * duration);
        float[] samples = new float[count];
        uint seed = 0x9E3779B9u ^ (uint)sound * 0x85EBCA6Bu;
        float phase = 0f, filteredNoise = 0f;
        float last = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / count;
            seed = seed * 1664525u + 1013904223u;
            float noise = ((seed >> 8) / 8388608f) - 1f;
            float frequency = Frequency(sound, t);
            phase += Mathf.PI * 2f * frequency / SampleRate;
            float tone = Mathf.Sin(phase);
            float envelope = Envelope(sound, t);
            float value;

            if (sound == AOTSoundEvent.DistrictWind)
            {
                filteredNoise = Mathf.Lerp(filteredNoise, noise, 0.015f);
                value = filteredNoise * envelope * 0.26f + tone * envelope * 0.025f;
            }
            else if (sound == AOTSoundEvent.TitanGrowl)
            {
                value = envelope * (tone * 0.55f + noise * 0.14f + Mathf.Sin(phase * 0.47f) * 0.24f);
            }
            else
            {
                float highPassed = noise - last * 0.72f;
                last = noise;
                float noiseMix = sound == AOTSoundEvent.TitanImpact || sound == AOTSoundEvent.HookFire ? 0.42f : 0.29f;
                value = envelope * (tone * 0.22f + highPassed * noiseMix);
            }
            samples[i] = Mathf.Clamp(value, -0.9f, 0.9f);
        }

        AudioClip result = AudioClip.Create("AOT " + sound, count, 1, SampleRate, false);
        result.SetData(samples, 0);
        result.hideFlags = HideFlags.HideAndDontSave;
        return result;
    }

    static float Duration(AOTSoundEvent sound)
    {
        switch (sound)
        {
            case AOTSoundEvent.TitanGrowl: return 0.72f;
            case AOTSoundEvent.DistrictWind: return 5f;
            case AOTSoundEvent.TitanImpact: return 0.34f;
            case AOTSoundEvent.HookFire: return 0.24f;
            case AOTSoundEvent.Boost: return 0.42f;
            default: return 0.3f;
        }
    }

    static float Frequency(AOTSoundEvent sound, float t)
    {
        switch (sound)
        {
            case AOTSoundEvent.TitanImpact: return Mathf.Lerp(170f, 68f, t);
            case AOTSoundEvent.HookFire: return Mathf.Lerp(620f, 190f, t);
            case AOTSoundEvent.HookRelease: return Mathf.Lerp(350f, 100f, t);
            case AOTSoundEvent.GasRelease: return Mathf.Lerp(430f, 95f, t);
            case AOTSoundEvent.Boost: return Mathf.Lerp(260f, 82f, t);
            case AOTSoundEvent.TitanGrowl: return 72f + Mathf.Sin(t * 13f) * 10f;
            case AOTSoundEvent.DistrictWind: return 96f + Mathf.Sin(t * 9f) * 19f;
            default: return Mathf.Lerp(760f, 105f, t);
        }
    }

    static float Envelope(AOTSoundEvent sound, float t)
    {
        if (sound == AOTSoundEvent.DistrictWind) return 0.8f + 0.2f * Mathf.Sin(t * Mathf.PI * 2f);
        if (sound == AOTSoundEvent.TitanGrowl) return Mathf.Sin(Mathf.PI * t) * (1f - 0.38f * t);
        if (sound == AOTSoundEvent.TitanImpact || sound == AOTSoundEvent.HookFire) return Mathf.Exp(-t * 9f);
        return Mathf.Pow(1f - t, 1.7f);
    }
}
