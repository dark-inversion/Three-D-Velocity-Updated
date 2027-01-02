/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): the online password is saved with the settings (onlinePassword), and the chosen jet type (jetType).
* Changes (2026, race tracks): currentTrack holds a TrackLibrary reference; Modes.onlineRace and isRacing for online races.
* Changes (2026, co-op strike): Modes.onlineStrike (13); isStrikeMission is also true in a co-op strike.
* Changes (2026, start-up crash): settings.tdv is opened read-only and shared, a file that cannot be opened no longer
* crashes the game at start-up, and saving goes through a temporary file and never stops the game.
* Changes (2026, training flight): training and the tutorial can use realistic flight (trainingRealisticFlight).
*/
using System;
using System.IO;
using BPCSharedComponent.ExtendedAudio;

namespace TDV
{
	public class Options
	{
		public enum VoiceModes: byte
		{
			none,
			selfVoice,
			screenReader
		}
		public enum Device : byte
		{
			keyboard,
			gameController
		}
		public enum difficulties : byte
		{
			easy = 1,
			hard = 2
		}
		public enum Modes : byte
		{
			none = 0,
			racing,
			deathMatch,
			training,
			mission,
			autoPlay,
			multiplayer,
			freeForAll = 8,
			oneOnOne,
			teamDeath,
			testing,
			/// <summary>An online race. The number matches the server's GameType race.</summary>
			onlineRace = 12,
			/// <summary>An online co-op strike mission. The number matches the server's GameType coopStrike.</summary>
			onlineStrike = 13
		}

		/// <summary>True in an offline race or an online one: the jets fly the track's straights and turns.</summary>
		public static bool isRacing
		{
			get { return mode == Modes.racing || mode == Modes.onlineRace; }
		}
		public static VoiceModes menuVoiceMode
		{
			get;
			set;
		}
		public static VoiceModes statusVoiceMode
		{
			get;
			set;
		}
		public static int hour
		{
			get;
			set;
		}
		public static int day
		{
			get;
			set;
		}
		public static int year
		{
			get;
			set;
		}

		// We need to make these explicit declarations so we can initialize their values. Otherwise,
		// writing to the options file for the first time will throw an error because these values will be null.
		private static bool m_playRIO = true;
		private static String m_ipOrDomain = "";
		private static String m_callSign = "";
		public static bool playRIO
		{
			get { return m_playRIO; }
			set { m_playRIO = value; }
		}
		/// <summary>
		/// The "Realistic flight" setting: jets follow FlightModel (thrust, drag, gravity, g limits, air density)
		/// instead of the classic arcade handling. On by default. Online, the game's host decides instead.
		/// </summary>
		public static bool realisticFlight = true;

		/// <summary>The jet type picked under "Choose your jet" (a Jet.Id). Saved last in settings.tdv.</summary>
		public static byte jetType = Jets.OriginalId;

		/// <summary>
		/// The "Auto-level" setting (see <see cref="AutoLevel"/>): letting go of the bank or nose keys eases the jet
		/// back to level. Off by default, as in the original game; saved last in settings.tdv, so older settings files leave it off.
		/// </summary>
		public static bool autoLevel = false;

		/// <summary>
		/// The "Missile guidance" setting for classic flight (2026, forum request): false flies missiles straight along
		/// the jet's heading, as in the original game; true makes a missile with a lock steer toward its target, as it
		/// does with realistic flight. Off by default; saved last in settings.tdv. Online, the game's host decides.
		/// </summary>
		public static bool heatSeekingMissiles = false;

		/// <summary>
		/// "Ground defenses in the final fight" (Dec 2026, forum request): in the original game every ground defense
		/// stops firing once the fight with Julius starts. On, the SAMs, towers, tanks and ships still standing keep
		/// firing at you, and their shots can hit Julius too. Off by default; saved last in settings.tdv.
		/// </summary>
		public static bool groundFireInFinalFight = false;

		/// <summary>Switches the setting and returns what to say about it.</summary>
		public static String toggleGroundFireInFinalFight()
		{
			groundFireInFinalFight = !groundFireInFinalFight;
			return groundFireInFinalFight
				? "Ground defenses in the final fight: on. Any you leave standing keep firing during the fight with Julius, and they can hit him too."
				: "Ground defenses in the final fight: off, as in the original. They stop firing once the fight with Julius starts.";
		}

		/// <summary>
		/// "Enemy skill" in the Strike missions list (Dec 2026, player request): how good the enemies are in every strike
		/// mission flown offline, or null for what each mission says. Saved last in settings.tdv.
		/// </summary>
		public static StrikeMissionSpec.Skill? enemySkill = null;

		/// <summary>The missile guidance of the online game being played, chosen by its host and sent by the server.</summary>
		public static bool onlineHeatSeekingMissiles;

		/// <summary>
		/// True if classic-flight missiles with a lock steer to their target right now. Online it follows the game's
		/// setting; training and the tutorial keep the original straight missiles.
		/// </summary>
		public static bool missilesSeekHeat
		{
			get
			{
				if (isPlayingOnline)
					return onlineHeatSeekingMissiles;
				return mode != Modes.training && heatSeekingMissiles;
			}
		}

		/// <summary>Switches missile guidance and returns what to say about it.</summary>
		public static String toggleMissileGuidance()
		{
			heatSeekingMissiles = !heatSeekingMissiles;
			return heatSeekingMissiles
				? "Missile guidance: heat-seeking. With classic flight, a missile with a lock steers toward its target, yours and the enemy's."
				: "Missile guidance: straight, as in the original. With classic flight, missiles fly straight along your heading, so line the target up before you fire.";
		}

		/// <summary>Turns Realistic flight on or off (Settings and the in-flight menu) and returns what to say about it.</summary>
		public static String toggleRealisticFlight()
		{
			realisticFlight = !realisticFlight;
			return realisticFlight
				? "Realistic flight on. Speed builds and bleeds off like a real jet, and it can stall. Online, the host's setting applies."
				: "Realistic flight off: classic flight, the simpler original handling. Online, the host's setting applies.";
		}

		/// <summary>
		/// The "Nose angle announcements" setting (see <see cref="NoseAngleCallout"/>): says how far the nose is up or down as
		/// you move it. Off by default on computers and on in the phone version, where tilting gives less feel for it.
		/// </summary>
		public static bool announceNoseAngle = OperatingSystem.IsAndroid();

		/// <summary>Turns the nose angle announcements on or off and returns what to say about it.</summary>
		public static String toggleNoseAngle()
		{
			announceNoseAngle = !announceNoseAngle;
			return announceNoseAngle
				? "Nose angle announcements on. When you move the nose up or down, you hear its angle in degrees, such as nose up 20."
				: "Nose angle announcements off.";
		}

		/// <summary>
		/// The "Target climb and dive announcements" setting (see <see cref="TargetClimbCallout"/>): says when the target
		/// you're locked on to climbs, dives or levels off. Off by default.
		/// </summary>
		public static bool announceTargetClimb = false;

		/// <summary>Turns the target climb and dive announcements on or off and returns what to say about it.</summary>
		public static String toggleTargetClimb()
		{
			announceTargetClimb = !announceTargetClimb;
			return announceTargetClimb
				? "Target climb and dive announcements on. You hear when the target you're locked on to starts climbing, starts diving, or levels off."
				: "Target climb and dive announcements off.";
		}

		/// <summary>Turns Auto-level on or off and returns what to say about it.</summary>
		public static String toggleAutoLevel()
		{
			autoLevel = !autoLevel;
			return autoLevel
				? "Auto-level on. When you let go of the bank or nose keys, the jet eases back to level."
				: "Auto-level off. The bank and nose stay where you leave them until you press the level key.";
		}

		/// <summary>
		/// The realistic flight setting of the online game being played, chosen by its host (or by the server for
		/// free-for-all) and sent by the server, so every player in a game flies by the same rules.
		/// </summary>
		public static bool onlineRealisticFlight;

		/// <summary>
		/// True if "Practice range" was chosen under Mode selection: an offline death match against slow target jets
		/// that never fire (see PracticeRange). Not saved; choosing any other mode turns it off.
		/// </summary>
		public static bool practiceRange;

		/// <summary>True while the game being played is the practice range.</summary>
		public static bool isPracticeRange
		{
			get { return practiceRange && !isPlayingOnline && mode == Modes.deathMatch; }
		}

		/// <summary>
		/// True if a strike mission was chosen under Mode selection: an offline death match whose objects come from a
		/// mission file (see StrikeMission). Not saved; choosing any other mode turns it off.
		/// </summary>
		public static bool strikeMission;

		/// <summary>True while the game being played is a strike mission, offline or a co-op strike online.</summary>
		public static bool isStrikeMission
		{
			get { return (strikeMission && !isPlayingOnline && mode == Modes.deathMatch) || mode == Modes.onlineStrike; }
		}

		/// <summary>
		/// True in games with ground targets: the story mission and strike missions. Online, the rules for computer
		/// pilots apply to the mission's own enemies only (see StrikeMission.isMissionEnemy), never to other players' jets.
		/// Weapons can then reach targets on
		/// the ground from altitude, computer pilots go after the player only and fight below the hard deck, and the
		/// hard deck warning isn't given.
		/// </summary>
		public static bool groundAttackRules
		{
			get { return mode == Modes.mission || isStrikeMission; }
		}

		/// <summary>
		/// True in the story missions. Their battles, the last one above all, were balanced around the original guns,
		/// shells and cruise missiles, so those keep their old strength there (Dec 30 2026, Cory's choice).
		/// </summary>
		public static bool isStory
		{
			get { return mode == Modes.mission; }
		}

		/// <summary>
		/// True if jets should use the realistic flight model right now. Online it follows the game's setting, so every
		/// player flies by the same rules. Training and the tutorial follow the choice made as they start.
		/// </summary>
		public static bool useRealisticFlight
		{
			get
			{
				if (isPlayingOnline)
					return onlineRealisticFlight;
				return mode == Modes.training ? trainingRealisticFlight : realisticFlight;
			}
		}

		/// <summary>
		/// How training and the tutorial fly: picked each time one starts (GameFlow.chooseTrainingFlight), and
		/// switched from the in-flight options menu during training. Not saved; the choice starts on the player's
		/// "Realistic flight" setting.
		/// </summary>
		public static bool trainingRealisticFlight;
		public static String ipOrDomain
		{
			get { return m_ipOrDomain; }
			set { m_ipOrDomain = value; }
		}
		/// <summary>
		/// The password last used to log on to a server. Saved with the settings so players don't have to retype it.
		/// </summary>
		public static String onlinePassword = "";

		public static String callSign
		{
			get { return m_callSign; }
			set { m_callSign = value; }
		}
		private static bool m_initializingLoad;
		private static bool m_loadedFromMainMenu;

		public static bool loadedFromMainMenu
		{
			get { return Options.m_loadedFromMainMenu; }
			set { Options.m_loadedFromMainMenu = value; }
		}

		public static bool initializingLoad
		{
			get { return Options.m_initializingLoad; }
			set { Options.m_initializingLoad = value; }
		}

		private static int m_entryMode;

		public static int entryMode
		{
			get { return m_entryMode; }
			set { m_entryMode = value; }
		}
		private static Projector.TeamColors m_team;
		public static Projector.TeamColors team
		{
			get { return m_team; }
			set { m_team = value; }
		}
		public static bool autoPlay;
		private static int m_launchCount;
		public static int launchCount
		{
			get { return m_launchCount; }
			set { m_launchCount = value; }
		}

		private static Device m_enabled = Device.keyboard;
		private static bool m_isPlayingOnline;
		private static bool m_announceVerticalRange = true;
		private static bool m_announceCourseChange = true;
		private static bool m_RPAutoTrigger = false;
		private static bool m_requestedShutdown;
		private static bool m_abortGame;
		private static bool m_serverEndedGame;
		private static byte m_laps = 3;
		private static Modes m_mode = Modes.none;
		////current track to be racing
		private static string m_track;
		private static bool m_isPaused;
		private static difficulties m_d;
		private static bool m_isMM1 = true;
		private static bool m_isMM2 = true;
		private static bool m_isMM3 = true;
		private static bool m_isMM4 = true;
		private static int m_verticalRangeAnnounceTime = 10000;
		private static bool m_demoExpired;
		private static bool m_isLoading;
		private static bool m_mutingThroughExternalThread;
		private static bool m_isDemo = true;

		public static bool isDemo
		{
			get { return Options.m_isDemo; }
			set { Options.m_isDemo = value; }
		}

		public static bool preorder
		{
			get;
			set;
		}

		public static bool RPAutoTrigger
		{
			get { return m_RPAutoTrigger; }
			set { m_RPAutoTrigger = value; }
		}

		public static bool mutingThroughExternalThread
		{
			get { return Options.m_mutingThroughExternalThread; }
			set { Options.m_mutingThroughExternalThread = value; }
		}

		public static Device enabled
		{
			get { return m_enabled; }
			set { m_enabled = value; }
		}

		public static bool isLoading
		{
			get { return (m_isLoading); }
			set { m_isLoading = value; }
		}


		public static bool isPlayingOnline
		{
			get { return (m_isPlayingOnline); }
			set { m_isPlayingOnline = value; }
		}

		public static bool demoExpired
		{
			get { return (m_demoExpired); }
			set { m_demoExpired = value; }
		}

		public static bool abortGame
		{
			get { return (m_abortGame); }
			set { m_abortGame = value; }
		}

		public static bool serverEndedGame
		{
			get { return m_serverEndedGame; }
			set { m_serverEndedGame = value; }
		}

		public static int verticalRangeAnnounceTime
		{
			get { return (m_verticalRangeAnnounceTime); }
			set { m_verticalRangeAnnounceTime = value; }
		}

		public static bool announceVerticalRange
		{
			get { return (m_announceVerticalRange); }
			set { m_announceVerticalRange = value; }
		}

		public static bool announceCourseChange
		{
			get { return (m_announceCourseChange); }
			set { m_announceCourseChange = value; }
		}

		////is game shutting down?
		public static bool requestedShutdown
		{
			get { return (m_requestedShutdown); }
			set { m_requestedShutdown = value; }
		}
		////first racing mode flag
		public static bool isMM1
		{
			get { return (m_isMM1); }
			set { m_isMM1 = value; }
		}
		////first death match mode flag
		public static bool isMM2
		{
			get { return (m_isMM2); }
			set { m_isMM2 = value; }
		}
		////first mission mode flag
		public static bool isMM3
		{
			get { return (m_isMM3); }
			set { m_isMM3 = value; }
		}
		//First startup sound flag
		public static bool isMM4
		{
			get { return m_isMM4; }
			set { m_isMM4 = value; }
		}

		public static bool isPaused
		{
			//syncLock m_isPaused
			// end syncLock
			get { return (m_isPaused); }
			//syncLock m_isPaused
			// end syncLock
			set { m_isPaused = value; }
		}
		public static difficulties difficulty
		{
			get { return (m_d); }
			set { m_d = value; }
		}
		public static byte laps
		{
			get { return (m_laps); }
		}
		public static Modes mode
		{
			get { return (m_mode); }
			set { m_mode = value; }
		}

		/// <summary>
		/// The track to race, as a TrackLibrary reference. A bare file name (as the story campaign sets) means a
		/// classic track in the tracks folder.
		/// </summary>
		public static string currentTrack
		{
			get { return (m_track != null && (m_track.Contains(":") || m_track.Contains("/"))) ? m_track : (Common.trackDirectory + "/" + m_track); }
			set { m_track = value; }
		}
		public static void setDifficulty(difficulties o)
		{
			difficulty = o;
		}
		public static difficulties getDifficulty()
		{
			return (difficulty);
		}
		public static void setMode(Modes m)
		{
			mode = m;
		}
		public static Modes getMode()
		{
			return (mode);
		}

		public static void writeToFile()
		{
			// Written to a temporary file and moved into place, and never fatal: if settings.tdv can't be written
			// (read-only, or held open by another copy of the game), the game carries on with its settings in memory.
			String path = Addendums.File.appPath + "/settings.tdv";
			String temp = path + ".tmp";
			try
			{
				writeSettings(temp);
				File.Move(temp, path, true);
			}
			catch (Exception e)
			{
				System.Diagnostics.Trace.WriteLine("Could not save settings.tdv: " + e.Message);
				try
				{
					File.Delete(temp);
				}
				catch (Exception)
				{
				}
			}
		}

		private static void writeSettings(String path)
		{
			using (BinaryWriter s = new BinaryWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None)))
			{
				writeSettings(s);
			}
		}

		private static void writeSettings(BinaryWriter s)
		{
			s.Write(Common.musicVolume);
			s.Write(Common.cutSceneVolume);
			s.Write(announceCourseChange);
			s.Write(RPAutoTrigger);
			s.Write(verticalRangeAnnounceTime);
			s.Write((byte)enabled);
			s.Write(launchCount);
			s.Write(Client.port);
			s.Write((int)SapiSpeech.source);
			s.Write(hour);
			s.Write(day);
			s.Write(year);
			s.Write(ipOrDomain);
			s.Write(callSign);
			s.Write(playRIO);
			s.Write((byte)menuVoiceMode);
			s.Write((byte)statusVoiceMode);
			s.Write(SapiSpeech.screenReaderRate);
			s.Write(realisticFlight);
			// The password is no longer kept here in plain text: servers.json keeps it, in the Keychain, keyring or
			// encrypted with the Windows account where it can (SecretStore.cs). The slot stays so the file still reads.
			s.Write("");
			s.Write(jetType);
			s.Write(autoLevel);
			s.Write(heatSeekingMissiles);
			s.Write(groundFireInFinalFight);
			s.Write(announceNoseAngle);
			s.Write((byte)(enemySkill == null ? 0 : (int)enemySkill + 1));
			s.Write(announceTargetClimb);
			s.Flush();
		}
		public static void readFromFile()
		{
			if (!File.Exists(Addendums.File.appPath + "/settings.tdv"))
				return;

			BinaryReader s = null;
			try
			{
				// Read-only and shared, so a read-only file or another copy of the game having it open can't stop the game starting.
				s = new BinaryReader(new FileStream(Addendums.File.appPath + "/settings.tdv", FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
				//dump file data into dummy vars so if there's an error, the game options won't contain strange data
				//caused by the stream erroring out unexpectedly.
				//if player is running outdated config, don't error out, just ignore the rest
				float musicVol = s.ReadSingle();
				Common.musicVolume = musicVol;
				musicVol = s.ReadSingle();
				Common.cutSceneVolume = musicVol;
				bool announceCourse = s.ReadBoolean();
				bool rp = s.ReadBoolean();
				int announceV = s.ReadInt32();
				byte en = s.ReadByte();
				int launchC = s.ReadInt32();
				int port = s.ReadInt32();
				int speechSource = s.ReadInt32();
				int ho = s.ReadInt32();
				int da = s.ReadInt32();
				int ye = s.ReadInt32();
				String ip = s.ReadString();
				String callSign = s.ReadString();
				announceCourseChange = announceCourse;
				RPAutoTrigger = rp;
				verticalRangeAnnounceTime = announceV;
				enabled = (Device)en;
				launchCount = launchC;
				Client.port = port;
				if (speechSource > SapiSpeech.lastSource)
					speechSource = (int)SapiSpeech.SpeechSource.auto;
				SapiSpeech.setSource((SapiSpeech.SpeechSource)speechSource);
				hour = ho;
				day = da;
				year = ye;
				Options.ipOrDomain = ip;
				Options.callSign = callSign;
				bool pr = s.ReadBoolean();
				playRIO = pr;
				byte sv = s.ReadByte();
				menuVoiceMode = (VoiceModes)sv;
				sv = s.ReadByte();
				statusVoiceMode = (VoiceModes)sv;
				float readerRate = s.ReadSingle();
				SapiSpeech.screenReaderRate = readerRate;
				// Added after the other settings, so settings files from older versions just leave it off.
				realisticFlight = s.ReadBoolean();
				onlinePassword = s.ReadString();
				byte jt = s.ReadByte();
				jetType = Jets.find(jt) != null ? jt : Jets.OriginalId;
				autoLevel = s.ReadBoolean();
				heatSeekingMissiles = s.ReadBoolean();
				groundFireInFinalFight = s.ReadBoolean();
				announceNoseAngle = s.ReadBoolean();
				byte skill = s.ReadByte();
				enemySkill = skill >= 1 && skill <= 3 ? (StrikeMissionSpec.Skill)(skill - 1) : null;
				announceTargetClimb = s.ReadBoolean();
			}
			catch (Exception e)
			{
				// Settings that can't be read are left at their defaults; the game still starts.
				System.Diagnostics.Trace.WriteLine("Could not read settings.tdv: " + e.Message);
			}
			finally
			{
				s?.Close();
			}
		}

	}
}
