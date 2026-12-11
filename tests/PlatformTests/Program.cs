/* Tests for the cross-platform sound code. See PlatformTests.csproj. */
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading;
using BPCSharedComponent.Platform;
using BPCSharedComponent.Platform.Sdl;

internal static class Program
{
	private static int failures;
	private const int rate = 48000;

	private static void check(string name, float actual, float expected, float tolerance = 0.002f)
	{
		bool ok = Math.Abs(actual - expected) <= tolerance;
		if (!ok)
			failures++;
		Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}: got {actual:0.0000}, expected {expected:0.0000}");
	}

	private static void check(string name, bool condition)
	{
		if (!condition)
			failures++;
		Console.WriteLine($"{(condition ? "ok  " : "FAIL")} {name}");
	}

	private static int Main(string[] args)
	{
		levelMath();
		mixer();
		fileNameCase();
		if (args.Length > 0)
			soundFiles(args[0]);
		Console.WriteLine(failures == 0 ? "All checks passed." : failures + " check(s) failed.");
		return failures == 0 ? 0 : 1;
	}

	/// <summary>
	/// GameFiles.Find: a sound named with different upper and lower case still loads on Linux.
	/// </summary>
	private static void fileNameCase()
	{
		string root = Path.Combine(Path.GetTempPath(), "tdv-case-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(root, "s", "n"));
		File.WriteAllText(Path.Combine(root, "s", "n", "menu.wav"), "");
		string old = Directory.GetCurrentDirectory();
		try {
			Directory.SetCurrentDirectory(root);
			check("file name as written", BPCSharedComponent.GameFiles.Find("s/n/menu.wav") == "s/n/menu.wav");
			string found = BPCSharedComponent.GameFiles.Find("S/N/Menu.WAV");
			check("file name in other case (got " + found + ")", File.Exists(found));
			check("missing file is returned unchanged", BPCSharedComponent.GameFiles.Find("s/n/none.wav") == "s/n/none.wav");
			string absolute = BPCSharedComponent.GameFiles.Find(Path.Combine(root, "S", "n", "MENU.wav"));
			check("absolute path in other case", File.Exists(absolute));
		} finally {
			Directory.SetCurrentDirectory(old);
			Directory.Delete(root, true);
		}
	}

	private static float[] m(float x, float y, float z, int channels = 1)
	{
		return X3DAudioMath.CalculateStereoMatrix(Vector3.Zero, new Vector3(0, 0, 1), new Vector3(0, 1, 0), new Vector3(x, y, z), channels);
	}

	/// <summary>
	/// Expected values follow X3DAudio's behavior as documented by FAudio: linear panning between the
	/// left (270 degrees) and right (90 degrees) speakers and 1/distance attenuation beyond distance 1.
	/// </summary>
	private static void levelMath()
	{
		Console.WriteLine("Level math (X3DAudio stereo):");
		float[] r = m(0, 0, 2);
		check("ahead at 2, left", r[0], 0.25f);
		check("ahead at 2, right", r[1], 0.25f);
		r = m(1, 0, 0);
		check("right at 1, left", r[0], 0f);
		check("right at 1, right", r[1], 1f);
		r = m(-4, 0, 0);
		check("left at 4, left", r[0], 0.25f);
		check("left at 4, right", r[1], 0f);
		r = m(0, 0, -0.5f);
		check("behind at 0.5, left", r[0], 0.5f);
		check("behind at 0.5, right", r[1], 0.5f);
		r = m(1, 0, 1);
		check("ahead-right 45 degrees, left", r[0], 0.25f / MathF.Sqrt(2f));
		check("ahead-right 45 degrees, right", r[1], 0.75f / MathF.Sqrt(2f));
		r = m(0, 0, 0);
		check("at the listener, left", r[0], 0.5f);
		check("at the listener, right", r[1], 0.5f);
		r = m(0, 3, 0);
		check("straight above at 3, left", r[0], 1f / 6f);
		r = X3DAudioMath.CalculateStereoMatrix(Vector3.Zero, new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(2, 0, 0), 1);
		check("listener turned right, sound ahead of it, left", r[0], 0.25f);
		check("listener turned right, sound ahead of it, right", r[1], 0.25f);
		r = m(1, 0, 0, 2);
		check("stereo sound: matrix size", r.Length, 4);
		check("stereo sound: only the first column is filled", r[2] + r[3], 0f);
	}

	private static WavFile tone(int channels, int frames, short left, short right)
	{
		byte[] wav;
		using (MemoryStream ms = new MemoryStream()) {
			BinaryWriter w = new BinaryWriter(ms);
			w.Write("RIFF".ToCharArray()); w.Write(36 + frames * channels * 2); w.Write("WAVE".ToCharArray());
			w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate);
			w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
			w.Write("data".ToCharArray()); w.Write(frames * channels * 2);
			for (int f = 0; f < frames; f++) {
				w.Write(left);
				if (channels == 2)
					w.Write(right);
			}
			w.Flush();
			wav = ms.ToArray();
		}
		return WavFile.Load(new MemoryStream(wav), "tone");
	}

	/// <summary>Renders 2048 frames and returns the average left and right levels of the middle part.</summary>
	private static (float left, float right) measure(OpenAlBackend b)
	{
		float[] buffer = new float[2048 * 2];
		b.Render(buffer, 2048);
		double l = 0, r = 0;
		int n = 0;
		for (int f = 512; f < 1536; f++, n++) {
			l += buffer[f * 2];
			r += buffer[f * 2 + 1];
		}
		return ((float)(l / n), (float)(r / n));
	}

	private static void mixer()
	{
		Console.WriteLine("Mixer (OpenAL Soft, rendered in memory):");
		OpenAlBackend b = new OpenAlBackend(rate);
		b.Initialize();
		const float level = 0.5f;
		short s = (short)(level * 32767);

		ISoundVoice mono = b.LoadSound(tone(1, rate * 4, s, s), AudioChannel.main, true);
		mono.Play(true, false);
		var lr = measure(b);
		check("mono sound, default levels, left", lr.left, level);
		check("mono sound, default levels, right", lr.right, level);
		b.SetPan(mono, -1f);
		lr = measure(b);
		check("panned fully left, left", lr.left, level);
		check("panned fully left, right", lr.right, 0f);
		b.SetPan(mono, 0.5f);
		lr = measure(b);
		check("panned half right, left", lr.left, level * 0.25f);
		check("panned half right, right", lr.right, level * 0.75f);
		b.SetListenerPosition(0, 0, 0);
		b.Apply3D(mono, 2, 0, 0, 0, 0, 0, Sound3DFlags.volume | Sound3DFlags.doppler);
		lr = measure(b);
		check("3D: right at 2, left", lr.left, 0f);
		check("3D: right at 2, right", lr.right, level * 0.5f);
		mono.Volume = 0.5f;
		lr = measure(b);
		check("voice volume 0.5, right", lr.right, level * 0.25f);
		b.SetVolume(AudioChannel.main, 0.5f);
		lr = measure(b);
		check("voice and main channel at 0.5, right", lr.right, level * 0.125f);
		b.SetVolume(AudioChannel.main, 1f);
		mono.Stop();
		lr = measure(b);
		check("stopped (paused): silent", Math.Abs(lr.left) + Math.Abs(lr.right), 0f);
		check("stopped (paused): still counts as queued, like XAudio2", mono.BuffersQueued == 1);
		mono.Dispose();

		ISoundVoice stereo = b.LoadSound(tone(2, rate * 4, s, (short)(s / 2)), AudioChannel.alwaysLoud, false);
		stereo.Play(true, false);
		lr = measure(b);
		check("stereo sound, left channel", lr.left, level);
		check("stereo sound, right channel", lr.right, level / 2);
		stereo.Dispose();

		int ended = 0;
		ISoundVoice shortSound = b.LoadSound(tone(1, 1000, s, s), AudioChannel.main, true);
		shortSound.StreamEnd += () => Interlocked.Increment(ref ended);
		shortSound.FrequencyRatio = 2f;
		shortSound.Play(true, false);
		check("short sound queued while playing", shortSound.BuffersQueued == 1);
		float[] buffer = new float[1000 * 2];
		b.Render(buffer, 600); // 1000 frames at double speed take 500.
		check("short sound at double speed has played out", shortSound.BuffersQueued == 0);
		Thread.Sleep(100);
		check("StreamEnd fired once", ended == 1);
		shortSound.Play(false, false);
		check("resuming a played-out sound plays nothing, like XAudio2", shortSound.BuffersQueued == 0);
		shortSound.Play(true, true);
		b.Render(buffer, 1000);
		check("looping sound keeps playing", shortSound.BuffersQueued == 1);
		shortSound.Dispose();

		IStreamVoice stream = b.CreateStream(AudioChannel.music, rate, 1);
		byte[] piece = new byte[rate * 2];
		for (int i = 0; i < rate; i++)
			BitConverter.GetBytes(s).CopyTo(piece, i * 2);
		stream.Submit(new List<byte[]> { piece, piece });
		check("stream: two pieces queued", stream.BuffersQueued == 2);
		stream.Start();
		b.SetVolume(AudioChannel.music, 0.5f);
		lr = measure(b);
		check("mono stream at music volume 0.5, left", lr.left, level * 0.5f);
		check("mono stream at music volume 0.5, right", lr.right, level * 0.5f);
		stream.Dispose();
		b.Dispose();
	}

	private static void soundFiles(string folder)
	{
		Console.WriteLine("Sound files in " + folder + ":");
		OpenAlBackend b = new OpenAlBackend(rate);
		b.Initialize();
		int count = 0, bad = 0;
		Dictionary<string, int> formats = new Dictionary<string, int>();
		foreach (string f in Directory.EnumerateFiles(folder, "*.wav", SearchOption.AllDirectories)) {
			try {
				WavFile w = WavFile.Load(f);
				string k = w.Channels + " channel(s), " + w.SampleRate + " Hz";
				formats[k] = formats.TryGetValue(k, out int c) ? c + 1 : 1;
				b.LoadSound(f, AudioChannel.main, false).Dispose();
				count++;
			} catch (Exception e) {
				bad++;
				Console.WriteLine("FAIL " + f + ": " + e.Message);
			}
		}
		foreach (var kv in formats)
			Console.WriteLine("     " + kv.Value + " file(s): " + kv.Key);
		failures += bad;
		check(count + " wave files loaded, " + bad + " failed", bad == 0 && count > 0);
		b.Dispose();
	}
}
