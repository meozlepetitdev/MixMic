using System;

namespace MixMic;

// Only the render thread mutates this state. Analyze the voice sidechain and
// the pre-fader music independently so ducking never drives the leveler.
internal sealed class SmartMix
{
    internal const int Window = 480; // stereo frames, 10 ms at 48 kHz
    const float TargetPower = .015849f; // -18 dBFS RMS
    int frames, speech, hold, quiet;
    float bass, band, voicePower, bandPower, musicPower, floor;
    float duck = 1, auto = 1, wanted = 1, average;
    bool lastDirect;
    internal volatile float GainDb, Reduction;
    internal volatile bool Speaking;

    internal void Reset()
    {
        frames = quiet = 0;
        musicPower = average = 0;
        duck = auto = wanted = 1;
        GainDb = Reduction = 0;
        ResetVoice();
    }

    void ResetVoice()
    {
        bass = band = voicePower = bandPower = floor = 0;
        speech = hold = 0;
        Speaking = false;
    }

    // Speech-like energy must persist for 30 ms. The two one-pole filters
    // are for detection only, never on the audible microphone path.
    void Listen(float directPeak, float sensitivity)
    {
        float level = lastDirect ? directPeak * .30f : (float)Math.Sqrt(voicePower / Window);
        bool inBand = lastDirect || bandPower > .34f * voicePower;
        float gate = Math.Max(.004f + .026f * (1-sensitivity)*(1-sensitivity), floor * 2.45f);
        bool voiced = inBand && level > gate * (hold>0 ? .72f : 1f);
        if (!voiced)
            floor += (Math.Min(.024f, level) - floor) * (level < floor ? .12f : .012f);
        speech = voiced ? Math.Min(3, speech+1) : 0;
        if (speech>=3) hold = 26;
        else if (hold>0) hold--;
        Speaking = hold>0;
        if (Math.Abs(bass)<1e-18f) bass=0;
        if (Math.Abs(band)<1e-18f) band=0;
    }

    void Normalize(float strength)
    {
        float power = musicPower / (2 * Window);
        // Gate fades and digital silence. Release stale gain after a pause.
        if (power < .00004f)
        {
            if (++quiet >= 40) { average = 0; wanted = 1; quiet = 40; }
            return;
        }
        quiet = 0;
        if (average == 0) average = power;
        else average += (power - average) * (power > average ? .04f : .009f);
        // Limit gain to [-12, +6] dB. Apply the amount in dB. A wide,
        // slow envelope preserves articulation and stereo balance.
        float dB = (float)(10 * Math.Log10(TargetPower / average));
        wanted = (float)Math.Pow(10, Math.Max(-12, Math.Min(6, dB)) * strength / 20);
    }

    internal void Process(float[] music, float[] voice, int count,
        bool detect, bool direct, float directPeak, float amount, float sensitivity, float recovery,
        bool level, float strength)
    {
        if (lastDirect != direct || !detect)
        {
            ResetVoice();
            lastDirect = direct;
        }
        if (!level) { wanted = 1; average = musicPower = 0; quiet = 0; }
        if (!detect && !level && duck == 1 && auto == 1) { frames = 0; return; }
        float release = 1f / (48000 * (.08f + .32f * recovery));
        for (int i=0; i<count; i+=2)
        {
            float l=music[i], r=music[i+1];
            if (level) musicPower += l*l+r*r;
            if (detect && !direct)
            {
                float v=.5f * (voice[i]+voice[i+1]);
                bass += .012f * (v-bass);
                band += .34f * (v-bass-band);
                voicePower += v*v;
                bandPower += band*band;
            }
            if (++frames == Window)
            {
                if (detect) Listen(directPeak, sensitivity);
                if (level) Normalize(strength);
                frames=0;
                voicePower=bandPower=musicPower=0;
            }
            float target = Speaking ? 1-amount : 1;
            duck += (target-duck) * (target<duck ? .00105f : !detect ? .00065f : release);
            auto += (wanted-auto) * (!level ? .00065f : wanted<auto ? .00018f : .000018f);
            float scale=duck*auto;
            music[i]=l*scale;
            music[i+1]=r*scale;
        }
        if (Math.Abs(duck-1)<.001f && !Speaking) duck=1;
        if (Math.Abs(auto-1)<.001f && wanted==1) auto=1;
        GainDb = auto==1 ? 0 : (float)(20*Math.Log10(auto));
        Reduction=1-duck;
    }
}
