using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;

namespace MixMic;

internal static class VoiceTests
{
	private static int checks;
	private static void Assert(bool ok, string detail)
	{
		if (!ok) throw new Exception(detail);
		checks++;
	}

	[STAThread]
	private static void Main()
	{
		L.Set("fr");
		Settings.Dir = Path.Combine(Path.GetTempPath(), "MixMic-voice-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Settings.Dir);
		try { SignalTests(); RoutingTests(); PacketTests(); PanelTests(); }
		finally { Directory.Delete(Settings.Dir, true); }
		Console.WriteLine($"{checks} voice checks passed");
	}

	private static float[] Tone(double hz)
	{
		var data = new float[96000];
		for (int i = 0; i < data.Length; i += 2)
		{
			double phase = Math.PI * hz * i / 48000;
			data[i] = (float)(.45 * Math.Sin(phase) + .09 * Math.Sin(2 * phase));
			data[i+1] = data[i] * .5f;
		}
		return data;
	}

	private static void SignalTests()
	{
		var dsp = new VoiceChanger();
		var dry = Tone(147);
		var bypass = (float[])dry.Clone();
		dsp.Process(bypass, bypass.Length, 0, 0);
		Assert(Array.TrueForAll(dry, v => !float.IsNaN(v)), "Finite test input");
		for (int i = 0; i < dry.Length; i++)
			if (dry[i] != bypass[i]) throw new Exception("Neutral must be bit-exact");

		foreach (int hz in new[] { 80, 110, 147, 220, 330, 380 })
		foreach (int shift in new[] { -40, -15, 0, 15, 40 })
		{
			dsp.Reset();
			float[] data = Tone(hz);
			dsp.Process(data, data.Length, shift, shift < 0 ? -6 : 6);
			double first = 0, last = 0;
			int n = 0;
			for (int i = 9600; i < data.Length; i += 2)
			{
				if (!(Math.Abs(data[i]) < .6f && data[i] == 2 * data[i+1])) throw new Exception("Peak or stereo image");
				if (data[i-2] < 0 && data[i] >= 0)
				{
					last = i / 2 - data[i] / (data[i] - data[i-2]);
					if (n++ == 0) first = last;
				}
			}
			double measured = 48000 * (n - 1) / (last - first);
			double expected = hz * Math.Pow(2, shift / 120.0);
			Assert(Math.Abs(measured/expected - 1) < .008, $"{hz} Hz, {shift} => {measured} vs {expected}");
		}
		// Tone only is causal. It must not consume a pitch buffer, reset
		// individual cycles or change the position of a plosive.
		dsp.Reset();
		var transient = new float[4096];
		transient[40] = transient[41] = .5f;
		dsp.Process(transient, transient.Length, 0, -4);
		Assert(transient[40] > .45f && transient[41] == transient[40], "No time shift in tone only");
		Assert(Math.Abs(transient[40 + VoiceChanger.DelayFrames * 2]) < .001f, "No delayed voice");
		dsp.Reset();
		var sweep = new float[96000];
		double phase = 0;
		for (int i = 0; i < sweep.Length; i += 2)
		{
			phase += 2 * Math.PI * (160 + 60 * Math.Sin(i * Math.PI / 24000)) / 48000;
			sweep[i] = sweep[i+1] = (float)(.45 * Math.Sin(phase));
		}
		dsp.Process(sweep, sweep.Length, -15, -3);
		for (int i = 4800; i < sweep.Length; i += 2)
			if (!(Math.Abs(sweep[i] - sweep[i-2]) < .045)) throw new Exception("Discontinuity in gliding vowel");
		Assert(Array.TrueForAll(sweep, v => Math.Abs(v) < .6f), "Stable gliding vowel");
		dsp.Reset();
		var impulse = new float[6000];
		impulse[2000] = 1;
		dsp.Process(impulse, impulse.Length, 30, 4);
		Assert(Array.IndexOf(impulse, 1f) == 2000 + VoiceChanger.DelayFrames * 2, "Unvoiced delay");
		dsp.Reset();
		var noise = new float[24000];
		var random = new Random(71);
		for (int i = 0; i < noise.Length; i += 2)
			noise[i] = noise[i+1] = (float)(random.NextDouble() - .5);
		var reference = (float[])noise.Clone();
		dsp.Process(noise, noise.Length, 30, 6);
		for (int i = 2000; i < noise.Length; i++) if (noise[i] != reference[i - 1536])
			throw new Exception("Unvoiced noise was shifted");
		dsp.Reset();
		var full = (float[])dry.Clone();
		dsp.Process(full, full.Length, -24, -4);
		dsp.Reset();
		int[] frames = { 1, 479, 128, 512, 96, 960 };
		var packet = new float[1920];
		int chunk = 0;
		for (int i = 0; i < dry.Length;)
		{
			int count = Math.Min(frames[chunk++ % frames.Length] * 2, dry.Length-i);
			Array.Copy(dry, i, packet, 0, count);
			dsp.Process(packet, count, -24, -4);
			for (int j = 0; j < count; j++) if (packet[j] != full[i+j]) throw new Exception("Packet boundary");
			i += count;
		}
		dsp.Reset();
		Array.Clear(packet, 0, packet.Length);
		dsp.Process(packet, packet.Length, -10, -2);
		Assert(Array.TrueForAll(packet, x => x == 0), "Reset removes previous voice");
	}

	private static void RoutingTests()
	{
		using var e = new Engine("Spotify", "Steam Streaming Microphone");
		var input = Tone(142);
		float[] data = new float[960];
		float[] packet = new float[960];
		float last = 0;
		for (int j = 0; j < 80; j++)
		{
			Array.Copy(input, j * data.Length, packet, 0, data.Length);
			Array.Copy(packet, data, data.Length);
			bool enabled = j >= 2 && j < 60;
			e.VoiceChange = enabled;
			e.VoiceMuted = j >= 25 && j < 35;
			e.OnVoice(data, data.Length);
			Assert(e.VoiceEffectActive == (enabled && !e.VoiceMuted), "Voice state");
			if (e.VoiceMuted || j == 35)
				Assert(Array.TrueForAll(data, x => x == 0), "No queued muted audio");
			if (!enabled && j != 60)
				for (int i = 0; i < data.Length; i++)
					if (packet[i] != data[i]) throw new Exception("Dry path changed");
			if (j == 24) Assert(data[300] != packet[300], "Processed microphone");
			if (j == 2 || j == 60)
				Assert(Math.Abs(data[0] - last) < .0001f, "Smooth switch");
			last = data[data.Length-2];
		}
	}

	private static void PacketTests()
	{
		// 10 ms capture, 512-frame denoiser output, two render cadences.
		foreach (int period in new[] { 96, 480 })
		foreach (int block in new[] { 480, 512 })
		{
			var changer = new VoiceChanger();
			var buffer = Ring.Voice();
			var limiter = new Limiter();
			var captured = new float[block * 2];
			var output = new float[period * 2];
			int pending = 0, index = 0;
			double energy = 0;
			for (int clock = 0; clock < 48000 * 3; clock += period)
			{
				if (clock % 480 == 0) pending += 480;
				while (pending >= block)
				{
					for (int i = 0; i < captured.Length; i += 2)
					{
						double t = index++ / 48000.0;
						double phase = 2 * Math.PI * 135 * t + 6 * Math.Sin(2 * Math.PI * 4 * t);
						captured[i] = captured[i+1] = (float)(.25 * Math.Sin(phase) + .1 * Math.Sin(3 * phase));
					}
					changer.Process(captured, captured.Length, -15, -3);
					buffer.Write(captured, captured.Length);
					pending -= block;
				}
				buffer.Read(output, output.Length);
				limiter.Process(output, output.Length);
				for (int i = 0; i < output.Length; i += 2) energy += output[i] * output[i];
			}
			Assert(buffer.Underruns == 0 && energy > 1000, "Stream continuity");
		}
	}

	private static void PanelTests()
	{
		Settings.ReduceMotion = true;
		using var engine = new Engine("Spotify", "Steam Streaming Microphone");
		using var media = new Media();
		using var perf = new Perf();
		using var panel = new Panel(engine, new Vr(), media, perf);
		void Refresh() { do { panel.Update(); } while (panel.Busy); }
		void Click(int x, int y)
		{
			Refresh();
			panel.Pointer(new Point(x,y), true);
			panel.Up();
			Refresh();
		}
		void Save(string name) => panel.Image.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name + ".png"));
		panel.Tab = 4;
		Click(340, 144);
		Assert(panel.Tab == 10, "Microphone navigation");
		Click(590, 236);
		Assert(!engine.VoiceChange, "No direct Steam Link effect");
		Save("voice-direct");
		Click(934, 530);
		Assert(panel.Tab == 4, "Routing shortcut");
		engine.MicId = "demo";
		engine.MicFound = true;
		Click(340, 144);
		Click(590, 236);
		Assert(engine.VoiceEffectRequested && engine.CanChangeVoice, "Enable changer");
		engine.VoiceEffectActive = true;
		engine.VoicePeak = .35f;
		Refresh();
		Save("voice-active");
		Assert(engine.VoiceDelayExtra == 16, "Pitch latency");
		Click(810, 535);
		Assert(engine.VoicePitch == 0 && engine.VoiceTone == -3 && engine.VoiceDelayExtra == 0, "Tone mode");
		Save("voice-natural");
		panel.NoiseSuppression = engine.DenoiseActive = true;
		Refresh();
		Save("voice-filters");
		panel.NoiseSuppression = engine.DenoiseActive = false;
		Click(158, 565);
		Assert(engine.VoiceTone == 3 && engine.VoicePitch == 15, "Clear profile");
		panel.Pointer(new Point(1208,321), true);
		panel.Key(Keys.Escape, false);
		Assert(engine.VoicePitch == 15, "Slider cancellation");
		Click(704, 321);
		Click(1212, 428);
		Assert(engine.VoicePitch == -40 && engine.VoiceTone == 8, "Signed slider limits");
		Settings.Save(engine);
		using var other = new Engine("Spotify", "Steam Streaming Microphone");
		Settings.Load(other);
		Assert(other.VoiceChange && other.VoicePitch == -40 && other.VoiceTone == 8, "Preferences roundtrip");
		Click(1110, 224);
		Assert(!engine.VoiceEffectRequested && engine.VoicePitch == 0 && engine.VoiceTone == 0, "Reset to original");
		Click(590, 145);
		Assert(panel.Tab == 5, "Latency navigation");
		File.WriteAllText(Path.Combine(Settings.Dir, "settings.txt"), "voiceTone=9\nvoicePitch=-99\n");
		Settings.Load(other);
		Assert(!other.VoiceChange && other.VoicePitch == -15 && other.VoiceTone == -3, "Safe defaults");
	}
}
