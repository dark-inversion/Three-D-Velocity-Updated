/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.IO;
using System.Text;
using BPCSharedComponent;
using BPCSharedComponent.ExtendedAudio;
using Microsoft.VisualBasic;
using System.Threading;
using BPCSharedComponent.ExtendedAudio;
using System.Collections.Generic;

namespace TDV
{

	public class SelfVoice
	{
		private static int globalCounter;
		private static string tempPath;
		private static bool usingTempPath;
		public static bool nStop;
		public static long CurrentFreq = 44100;
		private static string gSFilename;
		private static bool gNWait;
		private static bool gQuiet;
		private static float gNumber;
		private static Thread numThread = null;
		private static StringBuilder files;
		private static ExtendedAudioBuffer[] soundFiles;
		private static bool filesPlaying;
		private static Object locker = new object();
		private static bool threadRunning = false;
		[ThreadStatic]
		private static int menuDepth;
		private static bool gMenu;

		/// <summary>
		/// While the returned object is not disposed, recorded speech from this thread plays on the menu channel,
		/// which the game sound volume doesn't change. Outside menus (status announcements such as bank angle,
		/// altitude and speed) it follows the game sound volume.
		/// </summary>
		public static IDisposable menuScope()
		{
			menuDepth++;
			return new MenuScope();
		}

		private sealed class MenuScope : IDisposable
		{
			private bool disposed;
			public void Dispose()
			{
				if (disposed)
					return;
				disposed = true;
				menuDepth--;
			}
		}

		private static readonly HashSet<string> missingRecordings = new HashSet<string>();

		/// <summary>
		/// False if a recording isn't there, which is logged the first time. Text to speech then says the line (Cory's
		/// request); if the clip's words aren't known, it is left out. One missing clip shouldn't end the game.
		/// </summary>
		internal static bool hasRecording(string file)
		{
			if (File.Exists(GameFiles.Find(file)))
				return true;
			bool first;
			lock (missingRecordings)
				first = missingRecordings.Add(file);
			if (first)
				Common.logError(new FileNotFoundException("The recording " + file + " could not be found."), "Text to speech says it instead, if its words are known.");
			return false;
		}

		/// <summary>The words of a line of recordings, or "" if they aren't all known.</summary>
		internal static string wordsOf(string line)
		{
			return RecordingWords.of(line, n => KeyMap.actionName(n)) ?? "";
		}

		/// <summary>
		/// Says a line with text to speech in place of recordings. Like a recording, it goes on until it's done or
		/// something stops recorded speech (nStop), so newer announcements and menu moves cut it off.
		/// </summary>
		private static void sayLine(string words, bool wait)
		{
			SapiSpeech.speak(words);
			if (!wait)
				return;
			// The Mac's speech takes a moment to report that it has started.
			long started = Environment.TickCount64;
			while (!nStop && !SapiSpeech.isSpeaking() && Environment.TickCount64 - started < 1000)
				Thread.Sleep(5);
			while (!nStop && SapiSpeech.isSpeaking())
				Thread.Sleep(5);
			if (nStop)
				SapiSpeech.purge();
		}

		internal static void sayIfKnown(string words, SapiSpeech.SpeakFlag flag)
		{
			if (words.Length > 0)
				SapiSpeech.speak(words, flag);
		}

		/// <summary>
		/// Plays one recording to its end, or says it with text to speech if it's missing.
		/// </summary>
		/// <param name="text">The words to say; null to look them up.</param>
		internal static void playOrSay(string file, string text = null)
		{
			if (hasRecording(file))
				DSound.playAndWait(file);
			else
				sayIfKnown(text ?? wordsOf(file), SapiSpeech.SpeakFlag.noInterrupt);
		}

		/// <summary>
		/// Starts a recording and returns it, or starts text to speech and returns null if it's missing.
		/// </summary>
		internal static ExtendedAudioBuffer startOrSay(string file)
		{
			if (!hasRecording(file))
			{
				sayIfKnown(wordsOf(file), SapiSpeech.SpeakFlag.none);
				return null;
			}
			ExtendedAudioBuffer s = DSound.LoadSound(file);
			DSound.PlaySound(s, true, false);
			return s;
		}

		private static ExtendedAudioBuffer loadSpeech(string file)
		{
			return menuDepth > 0 ? DSound.LoadMenuSound(file) : DSound.LoadSoundAlwaysLoud(file);
		}

		public static void NumWait()
		{
			while (DSound.isPlaying(soundFiles[globalCounter]))
			{
				if (nStop)
					return;
				Thread.Sleep(0);
			}
		}
		private static void stopLastFile()
		{
			if (soundFiles != null
	&& soundFiles.Length > globalCounter
	&& soundFiles[globalCounter] != null)
			{
				if (DSound.isPlaying(soundFiles[globalCounter]))
					soundFiles[globalCounter].stop();
			}
		}
		public static void VoiceNumber(float number)
		{
			NLS("#" + number);
		}
		private static void processNumber(String number)
		{
			string SM = null;
			long smn = 0;
			string[] smd = null;
			SM = number;
			smn = SM.Length;
			smd = SM.Split('.');
			SM = smd[0];
			if (SM.Contains("-"))
			{
				SM = SM.Substring(1, SM.Length - 1);
				files.Append(numberSymbol("-") + "&");
			}
			smn = Strings.Len(SM);
			if (smn == 1) v1(SM);
			if (smn == 2) v2(SM);
			if (smn == 3) v3(SM);
			if (smn == 4) v4(SM);
			if (smn == 5) v5(SM);
			if (smn == 6) v6(SM);
			if (smn == 7) v7(SM);
			if (smn == 8) v8(SM);
			if (smn == 9) v9(SM);
			if (smd.Length - 1 > 0)
			{
				files.Append(numberSymbol("point") + "&");
				VPoint(smd[1]);
			}
		}

		//starts number voicing in new thread
		public static void VoiceNumber(float n, bool newThread)
		{
			//if something is already being voiced, stop it before starting this thread.
			lock (locker)
			{
				stopThread();
				threadRunning = true;
				//Next, initialize global parameter
				gNumber = n;
				//Finally, start new thread.
				numThread = new Thread(VoiceNumber);
				numThread.Start();
			}
		}

		//method that does the numbering in new thread
		//since this method will be called in anew thread,
		//its parameters will be initialized through global variables.
		//Therefore it is assumed that
		//gNumber is set before
		//this method is called.
		private static void VoiceNumber()
		{
			VoiceNumber(gNumber);
			purge();
			threadRunning = false;
		}

		private static void v1(string STRNumber)
		{
			files.Append(numPath + STRNumber + ".wav&");
		}
		private static void v2(string STRNumber)
		{
			//for teens
			if (Conversion.Val(STRNumber) >= 1 && Conversion.Val(STRNumber) <= 20)
				files.Append(numPath + Conversion.Val(STRNumber) + ".wav&");
			else
			{
				//leading 0s are dropped out, so it's got to be over 20
				if (Strings.Mid(STRNumber, 1, 1) != "0")
					files.Append(numPath + Strings.Mid(STRNumber, 1, 1) + "0.wav&");
				if (Strings.Mid(STRNumber, 2, 1) != "0")
					files.Append(numPath + Strings.Mid(STRNumber, 2, 1) + ".wav&");
			}
		}
		private static void v3(string STRNumber)
		{
			if (Conversion.Val(Strings.Mid(STRNumber, 1, 1)) > 0)
			{
				files.Append(numPath + Strings.Mid(STRNumber, 1, 1) + ".wav&");
				files.Append(numPath + "100.wav&");
				v2(Strings.Mid(STRNumber, 2, 2));
			}
			else
			{
				v2(Strings.Mid(STRNumber, 2, 2));
			}
		}
		private static void v4(string STRNumber)
		{
			if (Conversion.Val(Strings.Mid(STRNumber, 1, 1)) >= 1)
			{
				files.Append(numPath + Strings.Mid(STRNumber, 1, 1) + ".wav&");
				files.Append(numPath + "1000.wav&");
				v3(Strings.Mid(STRNumber, 2, 3));
			}
			else
			{
				v3(Strings.Mid(STRNumber, 2, 3));
			}
		}
		private static void v5(string STRNumber)
		{
			v2(Strings.Mid(STRNumber, 1, 2));
			files.Append(numPath + "1000.wav&");
			v3(Strings.Mid(STRNumber, 3, 3));
		}
		private static void v6(string STRNumber)
		{
			v3(Strings.Mid(STRNumber, 1, 3));
			if (Strings.Mid(STRNumber, 1, 3) != "000")
				files.Append(numPath + "1000.wav&");
			v3(Strings.Mid(STRNumber, 4, 3));
		}
		private static void v7(string STRNumber)
		{
			if (Strings.Mid(STRNumber, 1, 1) != "0")
			{
				files.Append(numPath + Strings.Mid(STRNumber, 1, 1) + ".wav&");
				files.Append(numPath + "1000000.wav&");
			}
			v6(Strings.Mid(STRNumber, 2, 6));
		}
		private static void v8(string STRNumber)
		{
			v2(Strings.Mid(STRNumber, 1, 2));
			files.Append(numPath + "1000000.wav&");
			v6(Strings.Mid(STRNumber, 3, 6));
		}
		private static void v9(string STRNumber)
		{
			v3(Strings.Mid(STRNumber, 1, 3));
			files.Append(numPath + "1000000.wav&");
			v6(Strings.Mid(STRNumber, 4, 6));
		}
		private static void VPoint(string STRNum)
		{
			short i = 0;
			for (i = 1; i <= Strings.Len(STRNum); i++)
			{
				files.Append(numPath + Strings.Mid(STRNum, i, 1) + ".wav&");
			}
		}

		public static void NLS(string sFilename, bool NWait, long TheRate)
		{
			try
			{
				// Safety net: if screen reader text reaches recorded speech (a speech setting mixup, such as
				// "Island at 4 o'clock" in the lock list), read it aloud instead of crashing on a missing sound file.
				if (SpeechText.isPlainText(sFilename))
				{
					System.Diagnostics.Trace.WriteLine("Recorded speech was given text, speaking it instead: " + sFilename);
					SapiSpeech.speak(sFilename.Replace('&', ' '), SapiSpeech.SpeakFlag.interruptable);
					return;
				}
				stopLastFile();
				filesPlaying = true;
				String line = sFilename;
				files = new StringBuilder();
				String[] SFiles = sFilename.Split('&');
				for (int i = 0; i < SFiles.Length; i++)
				{
					sFilename = SFiles[i];
					// An empty piece (from "a.wav&&b.wav") has no sound; it used to load the speech folder and crash.
					if (sFilename.Length == 0)
						continue;
					//if # is in front of array element author wants that element to be num voiced,
					//and it is not a .wav file.
					if (sFilename.Contains("#"))
						processNumber(
							sFilename.Substring(
							sFilename.IndexOf("#") + 1
							));
					else
					{
						//if reg .wav file
						sFilename = processFileName(sFilename);
						files.Append(sFilename);
						if (i != SFiles.Length - 1)
							files.Append("&");
					} //if not number
				} //loop

				//Now we have all the files to play.
				String[] wantedFiles = files.ToString().Split(new char[] { '&' }, StringSplitOptions.RemoveEmptyEntries);
				String[] finalFiles = Array.FindAll(wantedFiles, hasRecording);
				if (finalFiles.Length < wantedFiles.Length)
				{
					// Something wasn't recorded: say the whole line, so it's all in one voice and in order.
					String words = wordsOf(line);
					if (words.Length > 0)
					{
						sayLine(words, NWait || wantedFiles.Length > 1);
						filesPlaying = false;
						return;
					}
				}
				if (finalFiles.Length == 0)
				{ // nothing to play; the code below and purge() count on at least one file
					filesPlaying = false;
					return;
				}
				AnnouncementLog.addFiles(String.Join("&", finalFiles)); // for the "what just happened" key
				soundFiles = new ExtendedAudioBuffer[finalFiles.Length];
				bool firstLoop = true;
				for (globalCounter = 0; globalCounter < soundFiles.Length; globalCounter++)
				{
					if (firstLoop)
						soundFiles[globalCounter] = loadSpeech(finalFiles[globalCounter]);
					DSound.PlaySound(soundFiles[globalCounter], true, false);
					if (globalCounter < finalFiles.Length - 1)
						soundFiles[globalCounter + 1] = loadSpeech(finalFiles[globalCounter + 1]);
					firstLoop = false;
					//Next, if only playing one file, return since we're probably in a menu.
					if (soundFiles.Length != 1 || NWait)
						NumWait();

					if (nStop)
					{
						filesPlaying = false;
						return;
					}
				}

				//next, global counter may be == length
				//of array since we completed the loop
				//so back it up to stop properly.
				if (globalCounter == soundFiles.Length)
					globalCounter--;
				filesPlaying = false;
			}
			catch (Exception e)
			{
				Common.handleError(e);
			}
		}

		////Specifies filename, defaults NWait to true, and rate to 0--file rate
		public static void NLS(string sFilename)
		{
			NLS(sFilename, true, 0);
		}

		////Specifies filename, NWait, and efaults rate to 0--file rate
		public static void NLS(string sFilename, bool NWait)
		{
			NLS(sFilename, NWait, 0);
		}

		//plays self voice in new thread.
		public static void NLS(string sFilename, bool NWait, bool nThread, bool interrupt)
		{
			//first check to see if a thread is already running.
			//if it is, wait till it stops by setting the interrupt flag.
			lock (locker)
			{
				if (interrupt)
					stopThread();
				else
				{
					if (isThreadRunning())
						return;
				}

				threadRunning = true;
				//first initialize global parameters for
				//nls thread method.
				gSFilename = sFilename;
				gNWait = NWait;
				gQuiet = AnnouncementLog.isQuietOnThisThread; // a menu's items aren't announcements
				gMenu = menuDepth > 0; // a menu's items ignore the game sound volume

				//now start new thread,
				//and nls()will read parameters from global values.
				numThread = new Thread(NLS);
				numThread.Start();
			}
		}

		public static void NLS(string sFilename, bool NWait, bool nThread)
		{
			NLS(sFilename, NWait, nThread, true);
		}


		//since this method will be called in anew thread,
		//its parameters will be initialized through global variables.
		//Therefore it is assumed that
		//gSFilename and gNWait are set before
		//this method is called.
		private static void NLS()
		{
			if (gMenu)
				menuDepth++;
			if (gQuiet)
			{
				using (AnnouncementLog.quiet())
					NLS(gSFilename, gNWait);
			}
			else
				NLS(gSFilename, gNWait);
			purge();
			threadRunning = false;
		}

		public static void purge(bool waitForThread)
		{
			nStop = true; //let a new sound play properly without having to reset NStop to false.
			if (waitForThread)
				stopThread();
			while (filesPlaying)
				Thread.Sleep(5);
			if (!waitForThread)
			{ //stopthread() waits for thread to stop, so purge is already called and resources are cleaned up.
				stopLastFile();
				cleanUp(ref soundFiles);
			}
			usingTempPath = false;
			//have to wait for numThread to stop before resetting
			//nstop
			nStop = false;
		}

		public static void purge()
		{
			purge(false);
		}

		private static string numPath
		{
			get
			{
				if (usingTempPath)
					return (DSound.NumPath + "/" + tempPath);
				return (DSound.NumPath + "/");
			}
		}

		/// <summary>
		/// The recording for "point" or "-" (minus). Only the radar's number recordings (names starting with "n") have
		/// them, so a decimal or negative number in the other voice borrows the radar's instead of crashing.
		/// </summary>
		private static string numberSymbol(string symbol)
		{
			string file = numPath + symbol + ".wav";
			return File.Exists(GameFiles.Find(file)) ? file : DSound.NumPath + "/n" + symbol + ".wav";
		}

		public static bool setPathTo(string p, bool interrupt)
		{
			//First wait for current thread to exit.
			//that way we don't inadvertently change its path
			//in the middle of its execution!
			if (!interrupt && isThreadRunning())
				return false;
			purge(true);
			usingTempPath = true;
			tempPath = p;
			return true;
		}

		public static bool setPathTo(string p)
		{
			return setPathTo(p, true);
		}


		public static void resetPath()
		{
			purge(true);
			usingTempPath = false;
			tempPath = null;
		}

		private static void stopThread()
		{
			//guarantee: when thread stops, numThread==null.
			/*
			if (numThread != null) {
				nStop = true;
				while (numThread != null)
					Thread.Sleep(5);
				//nStop will be reset by the thread's termination call to purge()
			} else
			 * */
			nStop = true;
			while (threadRunning)
				Thread.Sleep(5);
			nStop = false; //let another soundplay
		}

		private static String processFileName(String sFileName)
		{
			if (Common.hasDirectory(sFileName))
				return (sFileName); //already chose path
			else
			{
				String newPath = "";
				newPath = DSound.NSoundPath + "/";
				newPath += sFileName;
				return (newPath);
			}
		}

		//returns true if a sound is playing in a thread,
		//false otherwise
		public static bool isThreadRunning()
		{
			return threadRunning;
		}

		private static void cleanUp(ref ExtendedAudioBuffer[] sounds)
		{
			if (sounds == null)
				return;
			for (int i = 0; i < sounds.Length; i++)
				DSound.unloadSound(ref sounds[i]);
			sounds = null;
		}

		public static String convertToWords(String value)
		{
			return SpokenNumbers.toWords(value) ?? value;
		}

	}
}
