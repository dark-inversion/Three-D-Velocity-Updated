/* Tests for the cross-platform sound code. See PlatformTests.csproj. */
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Platform;
using BPCSharedComponent.Platform.Sdl;
using BPCSharedComponent.Voice;

internal static partial class Program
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
		soundCache();
		fileNameCase();
		headphones();
		settingsAndDevices();
		voice();
		gamepads();
		menuStick();
		lostController();
		chatPanel();
		speechVoices();
		prismScreenReader();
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
		try
		{
			Directory.SetCurrentDirectory(root);
			check("file name as written", BPCSharedComponent.GameFiles.Find("s/n/menu.wav") == "s/n/menu.wav");
			string found = BPCSharedComponent.GameFiles.Find("S/N/Menu.WAV");
			check("file name in other case (got " + found + ")", File.Exists(found));
			check("missing file is returned unchanged", BPCSharedComponent.GameFiles.Find("s/n/none.wav") == "s/n/none.wav");
			string absolute = BPCSharedComponent.GameFiles.Find(Path.Combine(root, "S", "n", "MENU.wav"));
			check("absolute path in other case", File.Exists(absolute));
		}
		finally
		{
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
		using (MemoryStream ms = new MemoryStream())
		{
			BinaryWriter w = new BinaryWriter(ms);
			w.Write("RIFF".ToCharArray()); w.Write(36 + frames * channels * 2); w.Write("WAVE".ToCharArray());
			w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate);
			w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
			w.Write("data".ToCharArray()); w.Write(frames * channels * 2);
			for (int f = 0; f < frames; f++)
			{
				w.Write(left);
				if (channels == 2)
					w.Write(right);
			}
			w.Flush();
			wav = ms.ToArray();
		}
		return WavFile.Load(new MemoryStream(wav), "tone");
	}

	/// <summary>A mono sound that rises steadily from silence, so its level shows where playback is.</summary>
	private static WavFile rampSound(int frames)
	{
		byte[] wav;
		using (MemoryStream ms = new MemoryStream())
		{
			BinaryWriter w = new BinaryWriter(ms);
			w.Write("RIFF".ToCharArray()); w.Write(36 + frames * 2); w.Write("WAVE".ToCharArray());
			w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate);
			w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
			w.Write("data".ToCharArray()); w.Write(frames * 2);
			for (int f = 0; f < frames; f++)
				w.Write((short)(f * 32000L / frames));
			w.Flush();
			wav = ms.ToArray();
		}
		return WavFile.Load(new MemoryStream(wav), "ramp");
	}

	/// <summary>Renders 2048 frames and returns the average left and right levels of the middle part.</summary>
	private static (float left, float right) measure(OpenAlBackend b)
	{
		float[] buffer = new float[2048 * 2];
		b.Render(buffer, 2048);
		double l = 0, r = 0;
		int n = 0;
		for (int f = 512; f < 1536; f++, n++)
		{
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
		b.Apply3D(mono, 2, 0, 0, 0, 0, 0, Sound3DFlags.volume | Sound3DFlags.doppler, 1f);
		lr = measure(b);
		check("3D: right at 2, left", lr.left, 0f);
		check("3D: right at 2, right", lr.right, level * 0.5f);
		b.Apply3D(mono, 2, 0, 0, 0, 0, 0, Sound3DFlags.volume, 0.5f);
		check("3D: played at half level, right", measure(b).right, level * 0.25f);
		b.Apply3D(mono, 2, 0, 0, 0, 0, 0, Sound3DFlags.volume, 1f);
		b.Apply3D(mono, 8, 0, 0, 0, 0, 0, Sound3DFlags.volume, 1f);
		mono.Volume = 2.5f; // as a tank's engine plays (Tank.EngineLevel)
		check("3D: louder than its recording, right at 8", measure(b).right, level * 2.5f / 8f);
		b.Apply3D(mono, 2, 0, 0, 0, 0, 0, Sound3DFlags.volume, 1f);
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

		// The player's game sound volume (Shift+F6/F7) covers every game sound channel. The game's own
		// end-of-game lowering only touches the main channel. Menu sounds, voice chat and music are left alone.
		PlatformServices.Audio = b;
		DSound.setUserSoundVolume(0.5f);
		DSound.setVolumeOfSounds(0.2f);
		check("game volume 50%, game lowered to 20%: main channel", b.GetVolume(AudioChannel.main), 0.1f);
		check("game volume 50%: always-loud channel (own explosion, recorded announcements)", b.GetVolume(AudioChannel.alwaysLoud), 0.5f);
		check("game volume 50%: cut scene channel (radio, results, rain)", b.GetVolume(AudioChannel.cutScenes), 0.5f);
		check("game volume 50%: menu channel unchanged", b.GetVolume(AudioChannel.menu), 1f);
		check("game volume 50%: music unchanged", b.GetVolume(AudioChannel.music), 1f);
		ISoundVoice loud = b.LoadSound(tone(1, rate * 4, s, s), AudioChannel.alwaysLoud, false);
		loud.Play(true, false);
		lr = measure(b);
		check("always-loud sound at game volume 50%", lr.left, level * 0.5f);
		loud.Dispose();
		ISoundVoice menuSound = b.LoadSound(tone(1, rate * 4, s, s), AudioChannel.menu, false);
		menuSound.Play(true, false);
		lr = measure(b);
		check("menu sound at game volume 50%: full level", lr.left, level);
		menuSound.Dispose();
		DSound.setVolumeOfSounds(1f);
		DSound.setUserSoundVolume(1f);
		check("game volume back to 100%: always-loud channel", b.GetVolume(AudioChannel.alwaysLoud), 1f);
		PlatformServices.Audio = null;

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

		// The game calls play (without restart) on its engine sounds every frame. On XAudio2 that leaves a
		// playing sound alone; OpenAL's alSourcePlay would restart it from the beginning each time.
		ISoundVoice ramp = b.LoadSound(rampSound(8000), AudioChannel.main, false);
		ramp.Play(true, true);
		b.Render(buffer, 1000);
		// Look 200 frames on, past OpenAL Soft's short fade when a source starts.
		ramp.Play(false, true);
		b.Render(buffer, 201);
		check("playing again without restart continues where it was (" + buffer[400].ToString("0.000") + ")", buffer[400] > 0.12f);
		ramp.Stop();
		ramp.Play(false, true);
		b.Render(buffer, 201);
		check("resuming after stop continues where it was (" + buffer[400].ToString("0.000") + ")", buffer[400] > 0.14f);
		ramp.Play(true, true);
		b.Render(buffer, 201);
		check("restart goes back to the beginning (" + buffer[400].ToString("0.000") + ")", buffer[400] < 0.05f);
		ramp.Dispose();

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

	/// <summary>A mono burst of white noise, so HRTF filtering changes the level the way it would for real sounds.</summary>
	private static WavFile noise(int frames, float level)
	{
		Random random = new Random(1);
		byte[] wav;
		using (MemoryStream ms = new MemoryStream())
		{
			BinaryWriter w = new BinaryWriter(ms);
			w.Write("RIFF".ToCharArray()); w.Write(36 + frames * 2); w.Write("WAVE".ToCharArray());
			w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate);
			w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
			w.Write("data".ToCharArray()); w.Write(frames * 2);
			for (int f = 0; f < frames; f++)
				w.Write((short)((random.NextDouble() * 2 - 1) * level * 32767));
			w.Flush();
			wav = ms.ToArray();
		}
		return WavFile.Load(new MemoryStream(wav), "noise");
	}

	/// <summary>Renders a while and returns the RMS level of each side.</summary>
	private static (float left, float right) rms(OpenAlBackend b)
	{
		const int frames = 16384;
		float[] buffer = new float[frames * 2];
		b.Render(buffer, frames);
		double l = 0, r = 0;
		int n = 0;
		for (int f = 4096; f < frames; f++, n++)
		{
			l += buffer[f * 2] * buffer[f * 2];
			r += buffer[f * 2 + 1] * buffer[f * 2 + 1];
		}
		return ((float)Math.Sqrt(l / n), (float)Math.Sqrt(r / n));
	}

	private static float total((float left, float right) lr)
	{
		return MathF.Sqrt(lr.left * lr.left + lr.right * lr.right);
	}

	/// <summary>
	/// The "Headphone 3D audio" option: HRTF must really be on, sounds the game doesn't position must play
	/// exactly as before, and positioned sounds must keep about the same loudness and distance fading while
	/// gaining direction.
	/// </summary>
	private static void headphones()
	{
		Console.WriteLine("Headphone 3D audio (HRTF):");
		(string name, Vector3 at)[] places = {
			("ahead", new Vector3(0, 0, 2)), ("behind", new Vector3(0, 0, -2)),
			("left", new Vector3(-2, 0, 0)), ("right", new Vector3(2, 0, 0)),
			("above", new Vector3(0, 2, 0)), ("below", new Vector3(0, -2, 0)),
			("ahead-right", new Vector3(1.4f, 0, 1.4f))
		};
		WavFile wave = noise(rate * 8, 0.25f);

		// OpenAL has one current context per process, so the classic mix is measured first, on its own.
		OpenAlBackend classic = new OpenAlBackend(rate);
		classic.Initialize();
		check("classic mix has no HRTF", !classic.HrtfActive);
		ISoundVoice c = classic.LoadSound(wave, AudioChannel.main, false);
		c.Play(true, true);
		var classicLevels = new (float left, float right)[places.Length];
		for (int i = 0; i < places.Length; i++)
		{
			classic.Apply3D(c, places[i].at.X, places[i].at.Y, places[i].at.Z, 0, 0, 0, Sound3DFlags.volume, 1f);
			classicLevels[i] = rms(classic);
		}
		c.Dispose();
		classic.Dispose();

		OpenAlBackend hrtf = new OpenAlBackend(rate, true);
		hrtf.Initialize();
		check("HRTF is active (" + (hrtf.HrtfName ?? "none") + ")", hrtf.HrtfActive);
		const float level = 0.5f;
		short s = (short)(level * 32767);
		ISoundVoice plain = hrtf.LoadSound(tone(1, rate * 4, s, s), AudioChannel.main, false);
		plain.Play(true, true);
		var lr = measure(hrtf);
		check("unpositioned mono sound, left, unchanged", lr.left, level);
		check("unpositioned mono sound, right, unchanged", lr.right, level);
		hrtf.SetPan(plain, 0.5f);
		lr = measure(hrtf);
		check("panned half right, left, unchanged", lr.left, level * 0.25f);
		check("panned half right, right, unchanged", lr.right, level * 0.75f);
		plain.Dispose();
		ISoundVoice stereo = hrtf.LoadSound(tone(2, rate * 4, s, (short)(s / 2)), AudioChannel.alwaysLoud, false);
		stereo.Play(true, true);
		lr = measure(hrtf);
		check("stereo sound, left, unchanged", lr.left, level);
		check("stereo sound, right, unchanged", lr.right, level / 2);
		// The roll sounds are stereo: they used to come from the left whichever way they were panned.
		const float both = (level + level / 2) / 2;
		hrtf.SetPan(stereo, 1f);
		lr = measure(hrtf);
		check("stereo sound panned right, left is silent", lr.left, 0f);
		check("stereo sound panned right, right has both sides", lr.right, both);
		hrtf.SetPan(stereo, -1f);
		lr = measure(hrtf);
		check("stereo sound panned left, left has both sides", lr.left, both);
		check("stereo sound panned left, right is silent", lr.right, 0f);
		hrtf.SetPan(stereo, 0f);
		lr = measure(hrtf);
		check("stereo sound panned center, left, unchanged", lr.left, level);
		check("stereo sound panned center, right, unchanged", lr.right, level / 2);
		float[] surround = PanLevels.Calculate(2, 6, new[] { 0, 4 }, new[] { 1, 5 }, 1f);
		check("stereo sound panned right on 5.1 speakers", string.Join(" ", surround) == "0 0 0.5 0.5 0 0 0 0 0 0 0.5 0.5");
		float[] mono51 = PanLevels.Calculate(1, 6, new[] { 0, 4 }, new[] { 1, 5 }, 0.5f);
		check("mono sound on 5.1 speakers as before", string.Join(" ", mono51) == "0.25 0.75 0 0 0.25 0.75");
		stereo.Dispose();

		ISoundVoice h = hrtf.LoadSound(wave, AudioChannel.main, false);
		h.Play(true, true);
		double ratioSum = 0;
		for (int i = 0; i < places.Length; i++)
		{
			var p = places[i];
			hrtf.Apply3D(h, p.at.X, p.at.Y, p.at.Z, 0, 0, 0, Sound3DFlags.volume, 1f);
			var cl = classicLevels[i];
			var hl = rms(hrtf);
			float ratio = total(hl) / total(cl);
			ratioSum += ratio;
			Console.WriteLine($"     {p.name}: classic L {cl.left:0.0000} R {cl.right:0.0000}, HRTF L {hl.left:0.0000} R {hl.right:0.0000}, loudness ratio {ratio:0.00}");
			check(p.name + ": loudness within 3 dB of the classic mix", ratio > 0.707f && ratio < 1.414f);
			if (p.name == "left")
				check("left: louder in the left ear", hl.left > hl.right * 1.5f);
			if (p.name == "right")
				check("right: louder in the right ear", hl.right > hl.left * 1.5f);
		}
		Console.WriteLine($"     average loudness ratio {ratioSum / places.Length:0.00}");
		hrtf.Apply3D(h, 0, 0, 2, 0, 0, 0, Sound3DFlags.volume, 1f);
		float near = total(rms(hrtf));
		hrtf.Apply3D(h, 0, 0, 8, 0, 0, 0, Sound3DFlags.volume, 1f);
		float far = total(rms(hrtf));
		check("distance fading as before: 4 times as far is a quarter as loud", far / near, 0.25f, 0.01f);
		hrtf.Apply3D(h, 0, 0, 8, 0, 0, 0, Sound3DFlags.volume, 0.5f);
		check("a sound played at half level is half as loud", total(rms(hrtf)) / far, 0.5f, 0.01f);
		hrtf.Apply3D(h, 0, 0, 8, 0, 0, 0, Sound3DFlags.volume, 1f);
		h.Volume = 0.5f;
		check("voice volume still applies", total(rms(hrtf)) / far, 0.5f, 0.01f);
		hrtf.SetPan(h, -1f);
		lr = rms(hrtf);
		check("panning a positioned sound goes back to the classic mix", lr.right < 1e-4f && lr.left > 0.01f);
		h.Dispose();
		hrtf.Dispose();
	}

	private static void settingsAndDevices()
	{
		Console.WriteLine("Audio settings and devices:");
		string folder = Path.Combine(Path.GetTempPath(), "tdv-audio-test-" + Environment.ProcessId);
		AudioSettings a = AudioSettings.Load(folder);
		check("defaults: headphone audio off", !a.Headphone3D);
		check("defaults: system default devices", a.OutputDevice == null && a.InputDevice == null);
		a.Headphone3D = true;
		a.OutputDevice = "Headphones (USB Audio)";
		a.InputDevice = "Microphone\nwith a line break";
		a.Save();
		AudioSettings b = AudioSettings.Load(folder);
		check("saved: headphone audio on", b.Headphone3D);
		check("saved: output device", b.OutputDevice == "Headphones (USB Audio)");
		check("saved: microphone (line breaks removed)", b.InputDevice == "Microphone with a line break");
		b.OutputDevice = null;
		b.Save();
		check("back to the system default", AudioSettings.Load(folder).OutputDevice == null);
		check("defaults: sound and voice volume 100 percent", b.SoundVolume == 100 && b.VoiceVolume == 100);
		b.SoundVolume = 70;
		b.VoiceVolume = 150;
		b.Save();
		AudioSettings c = AudioSettings.Load(folder);
		check("saved: sound 70, voice 150 percent", c.SoundVolume == 70 && c.VoiceVolume == 150);
		c.SoundVolume = 300;
		c.VoiceVolume = -5;
		check("volumes are kept in range", c.SoundVolume == 100 && c.VoiceVolume == 0);
		File.AppendAllText(Path.Combine(folder, AudioSettings.FileName), "soundvolume=loud\n");
		check("a damaged volume line gives the default", AudioSettings.Load(folder).SoundVolume == 100);
		Directory.Delete(folder, true);

		short[] pcm = { 1000, -1000, 30000, -30000 };
		VoicePlayer.ApplyGain(pcm, pcm.Length, 0.5f);
		check("voice volume 50 percent halves samples", pcm[0] == 500 && pcm[1] == -500 && pcm[2] == 15000);
		pcm = new short[] { 1000, 30000, -30000 };
		VoicePlayer.ApplyGain(pcm, pcm.Length, 2f);
		check("voice volume 200 percent doubles and clips", pcm[0] == 2000 && pcm[1] == short.MaxValue && pcm[2] == short.MinValue);

		IList<string> outputs = OpenAlDevices.Outputs();
		IList<string> inputs = OpenAlDevices.Inputs();
		Console.WriteLine("     outputs: " + string.Join(", ", outputs) + "; inputs: " + string.Join(", ", inputs));
		check("output devices can be listed", outputs != null);
		check("an unknown device name opens the default", OpenAlDevices.OutputSpecifier("No such device") == null);
		check("the prefix is left out of names", OpenAlDevices.DisplayName("OpenAL Soft on Speakers") == "Speakers");
	}

	/// <summary>
	/// Voice chat: Opus encoding at the expected size, and playback that waits a moment, then plays,
	/// drops late packets and covers lost ones.
	/// </summary>
	private static void voice()
	{
		Console.WriteLine("Voice chat:");
		VoiceEncoder encoder = new VoiceEncoder();
		short[] second = new short[VoiceFormat.SampleRate];
		for (int i = 0; i < second.Length; i++)
			second[i] = (short)(Math.Sin(2 * Math.PI * 300 * i / VoiceFormat.SampleRate) * 8000);
		List<List<byte[]>> packets = new List<List<byte[]>>();
		for (int i = 0; i < second.Length; i += 1000)
		{
			short[] piece = new short[Math.Min(1000, second.Length - i)];
			Array.Copy(second, i, piece, 0, piece.Length);
			packets.AddRange(encoder.Add(piece, piece.Length));
		}
		List<byte[]> last = encoder.Flush();
		check("one second makes 25 packets of 40 ms", packets.Count, 25, 0);
		check("with nothing left over", last == null);
		int bytes = 0;
		foreach (List<byte[]> p in packets)
			foreach (byte[] f in p)
				bytes += f.Length;
		Console.WriteLine($"     {bytes} bytes for one second of speech-like sound");
		check("about 20 kbit/s (under 3.5 KB a second)", bytes < 3500 && bytes > 1000);

		OpenAlBackend b = new OpenAlBackend(rate);
		b.Initialize();
		VoicePlayer player = new VoicePlayer(b, AudioChannel.alwaysLoud);
		DateTime t = DateTime.UtcNow;
		player.Receive(0, packets[0], t);
		check("waits for a cushion before playing", !player.Playing);
		player.Tick(t.AddMilliseconds(50));
		check("still waiting while more is coming", !player.Playing);
		player.Receive(1, packets[1], t.AddMilliseconds(40));
		player.Receive(2, packets[2], t.AddMilliseconds(80));
		check("plays once 120 ms is in hand", player.Playing);
		check("6 frames queued", player.QueuedFrames, 6, 0);
		player.Receive(2, packets[2], t.AddMilliseconds(90));
		check("a repeated packet is dropped", player.QueuedFrames, 6, 0);
		player.Receive(4, packets[4], t.AddMilliseconds(160));
		check("a lost packet is covered (2 concealed + 2 new frames)", player.QueuedFrames, 10, 0);
		player.Receive(3, packets[3], t.AddMilliseconds(170));
		check("the lost packet arriving late is dropped", player.QueuedFrames, 10, 0);
		var lr = rms(b);
		Console.WriteLine($"     playback level L {lr.left:0.0000} R {lr.right:0.0000}");
		check("the voice is heard on both sides", lr.left > 0.02f && lr.right > 0.02f);

		// That played everything queued, so the stream ran dry, as it does when the network is a little late.
		int before = player.DelayMs;
		player.Receive(5, packets[5], t.AddMilliseconds(200));
		check("a packet after running dry is queued, not thrown away", player.QueuedFrames, 2, 0);
		check("running dry waits for a cushion again instead of playing bits as they come", !player.Playing);
		check("and the cushion grows", player.DelayMs >= before + VoicePlayer.DelayStepMs - 1);
		for (int i = 6; i < 12 && !player.Playing; i++)
			player.Receive((ushort)i, packets[i], t.AddMilliseconds(200 + (i - 5) * 40));
		check("plays again once the bigger cushion is in hand", player.Playing && player.QueuedFrames * VoicePlayer.FrameMs >= player.DelayMs);
		lr = rms(b);
		Console.WriteLine($"     after running dry: L {lr.left:0.0000} R {lr.right:0.0000}");
		check("and is heard", lr.left > 0.02f && lr.right > 0.02f);

		// The network stalls, then everything it held arrives at once.
		DateTime burst = t.AddMilliseconds(1000);
		for (int i = 12; i < 25; i++)
			player.Receive((ushort)i, packets[i], burst);
		check("after a burst it plays", player.Playing);
		check("and skips ahead rather than staying behind", player.QueuedFrames * VoicePlayer.FrameMs <= player.DelayMs + VoicePlayer.CatchUpMs);
		rms(b);

		DateTime word = t.AddMilliseconds(3000);
		player.Receive(0, packets[0], word);
		check("after a pause, talking starts fresh (sequence restarts are fine)", player.QueuedFrames, 2, 0);
		player.Tick(word.AddMilliseconds(VoicePlayer.FlushAfterMs + 10));
		check("a word shorter than the cushion still plays", player.Playing);
		player.Dispose();

		VoicePlayer uneven = new VoicePlayer(b, AudioChannel.alwaysLoud);
		DateTime u = t.AddMilliseconds(5000);
		for (int i = 0; i < 20; i++)
			uneven.Receive((ushort)i, packets[i], u.AddMilliseconds(i * 40 + (i % 2 == 0 ? 0 : 60)));
		Console.WriteLine($"     cushion on an uneven connection: {uneven.DelayMs} ms");
		check("an uneven connection keeps a bigger cushion", uneven.DelayMs > 120);
		uneven.Dispose();
		VoicePlayer steady = new VoicePlayer(b, AudioChannel.alwaysLoud);
		for (int i = 0; i < 20; i++)
			steady.Receive((ushort)i, packets[i], u.AddMilliseconds(i * 40 + 2000));
		check("a steady connection keeps a small one", steady.DelayMs <= VoicePlayer.StartDelayMs);
		steady.Dispose();
		b.Dispose();
	}

	private static void soundFiles(string folder)
	{
		Console.WriteLine("Sound files in " + folder + ":");
		OpenAlBackend b = new OpenAlBackend(rate);
		b.Initialize();
		int count = 0, bad = 0;
		Dictionary<string, int> formats = new Dictionary<string, int>();
		foreach (string f in Directory.EnumerateFiles(folder, "*.wav", SearchOption.AllDirectories))
		{
			try
			{
				WavFile w = WavFile.Load(f);
				string k = w.Channels + " channel(s), " + w.SampleRate + " Hz";
				formats[k] = formats.TryGetValue(k, out int c) ? c + 1 : 1;
				b.LoadSound(f, AudioChannel.main, false).Dispose();
				count++;
			}
			catch (Exception e)
			{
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

	/// <summary>
	/// The system voice's voice and speed: settings, the voice lists of "say" and "spd-say", and the arguments given to them.
	/// </summary>
	private static void speechVoices()
	{
		Console.WriteLine("Speech voice and speed:");
		string folder = Path.Combine(Path.GetTempPath(), "tdv-speech-test-" + Environment.ProcessId);
		try
		{
			AudioSettings a = AudioSettings.Load(folder);
			check("defaults: system voice and normal speed", a.SpeechVoice == null && a.SpeechRate == 0);
			a.SpeechVoice = "Eddy (English (US))";
			a.SpeechRate = 25;
			a.Save();
			AudioSettings b = AudioSettings.Load(folder);
			check("saved voice", b.SpeechVoice == "Eddy (English (US))");
			check("speed is kept within -10 to 10", b.SpeechRate == AudioSettings.MaxSpeechRate);
			b.SpeechRate = -3;
			b.SpeechVoice = null;
			b.Save();
			AudioSettings c = AudioSettings.Load(folder);
			check("saved slower speed and default voice", c.SpeechRate == -3 && c.SpeechVoice == null);
			check("Apple speech voice defaults to none", c.AppleVoice == null);
			c.AppleVoice = "com.apple.voice.premium.en-US.Zoe";
			c.Save();
			check("Apple speech voice is saved apart from the say voice", AudioSettings.Load(folder).AppleVoice == "com.apple.voice.premium.en-US.Zoe" && AudioSettings.Load(folder).SpeechVoice == null);
		}
		finally
		{
			try { Directory.Delete(folder, true); } catch (IOException) { }
		}

		string sayOutput = "Albert              en_US    # Hello! My name is Albert.\n"
			+ "Bad News            en_US    # Hello! My name is Bad News.\n"
			+ "Eddy (English (US)) en_US    # Hello! My name is Eddy.\n"
			+ "Fiona (Enhanced)    en_GB-u-sd-gbsct # Hello! My name is Fiona.\n"
			+ "Ting-Ting           zh_CN    # 你好！我叫婷婷。\n"
			+ "\n";
		string[] say = VoiceLists.ParseSayVoices(sayOutput);
		check("say voices: " + string.Join(" | ", say), say.Length == 5 && say[1] == "Bad News" && say[2] == "Eddy (English (US))"
			&& say[3] == "Fiona (Enhanced)" && say[4] == "Ting-Ting");

		string spdOutput = "                NAME     LANGUAGE  VARIANT\n"
			+ "           afrikaans          af             none\n"
			+ "    English (America)      en-US             none\n"
			+ "\n";
		string[] spd = VoiceLists.ParseSpdVoices(spdOutput);
		check("spd-say voices: " + string.Join(" | ", spd), spd.Length == 2 && spd[0] == "afrikaans" && spd[1] == "English (America)");

		check("say speed 0 is 175 words a minute", VoiceLists.SayWordsPerMinute(0) == 175);
		check("say speed rises with the setting", VoiceLists.SayWordsPerMinute(5) > 175 && VoiceLists.SayWordsPerMinute(-5) < 175);
		check("say speed stays sensible", VoiceLists.SayWordsPerMinute(-10) >= 60 && VoiceLists.SayWordsPerMinute(10) <= 500);
		check("spd-say speed", VoiceLists.SpdRate(-10) == -100 && VoiceLists.SpdRate(4) == 40);

		check("Apple speech speed 0 is Apple's normal 0.5", VoiceLists.AppleRate(0) == 0.5f);
		check("Apple speech speed range", VoiceLists.AppleRate(-10) == 0f && VoiceLists.AppleRate(10) == 1f && VoiceLists.AppleRate(4) > 0.5f);
		EngineVoice[] apple = VoiceLists.SortEngineVoices(new[] {
			new EngineVoice("com.apple.voice.compact.fr-FR.Thomas", "Thomas", "fr-FR"),
			new EngineVoice("com.apple.voice.enhanced.en-GB.Daniel", "Daniel", "en-GB"),
			new EngineVoice("com.apple.voice.premium.en-US.Zoe", "Zoe", "en-US"),
			new EngineVoice("com.apple.voice.compact.en-US.Samantha", "Samantha", "en-US"),
		}, "en-US");
		check("Apple voices: own language first, then same language, then others: " + string.Join(" | ", Array.ConvertAll(apple, v => v.SpokenName)),
			apple[0].Name == "Samantha" && apple[1].Name == "Zoe" && apple[2].Name == "Daniel" && apple[3].Name == "Thomas");
		check("Apple voice names say premium and enhanced", apple[1].SpokenName == "Zoe, en-US, premium" && apple[2].SpokenName == "Daniel, en-GB, enhanced"
			&& apple[0].SpokenName == "Samantha, en-US");

		string[] plain = MacSpeech.VoiceArguments(true, null, 0);
		check("say with no choices keeps the system settings", plain.Length == 1 && plain[0] == "--");
		string[] chosen = MacSpeech.VoiceArguments(true, "Bad News", 2);
		check("say with a voice and speed: " + string.Join(" ", chosen),
			string.Join(" ", chosen) == "-v Bad News -r " + VoiceLists.SayWordsPerMinute(2) + " --" && chosen.Length == 5);
		string[] linux = MacSpeech.VoiceArguments(false, "afrikaans", -1);
		check("spd-say with a voice and speed", string.Join("|", linux) == "--wait|-y|afrikaans|-r|-10|--");
	}
}
