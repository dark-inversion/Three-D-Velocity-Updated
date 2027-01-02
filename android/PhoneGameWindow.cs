/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;
using System.Collections.Generic;
using System.Threading;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
using BPCSharedComponent.Platform;
using BPCSharedComponent.Platform.Sdl;

namespace TDV
{
	/// <summary>
	/// The game's window on a phone (see IGameWindow and SdlGameWindow). Typing uses Android's own text box, which
	/// TalkBack and every keyboard can read. In the chat room, swipes move between the message, the history and the
	/// list of who is here, as Tab and the arrows do on a computer (ChatPanel).
	/// </summary>
	public sealed class PhoneGameWindow : IGameWindow
	{
		private readonly ChatPanel chat = new ChatPanel();
		private volatile bool canceled;
		private volatile bool inChat;
		private readonly object privateLock = new object();
		private String privateTag, privateName;

		public static void Run()
		{
			PhoneGameWindow window = new PhoneGameWindow();
			Common.gameHasFocus = true;
			Common.mainGUI = window;
			DSound.initialize(Addendums.File.commonAppPath);
			Common.applySavedVolumes();
			DXInput.DInputInit(IntPtr.Zero);
			Aircraft.stickRolls = PhoneInput.Instance.Steers != PhoneInput.Steering.tilt;
			VoiceChat.openMicrophone = (name, rate) => new PhoneMicrophone(rate);
			PhoneInput.Instance.TiltActive = () => TouchControls.Instance.TiltFlies;
			new Thread(GameFlow.startGame) { Name = "Game" }.Start();
			MainActivity.GameStarted = true;
			Interruptions.GameReady();
		}

		public String receiveInput(String defaultText, bool password, String label)
		{
			DXInput.releaseKeyboard();
			String result = askText(defaultText, password, String.IsNullOrEmpty(label) ? "Edit text" : label);
			canceled = result == null;
			PhoneInput.Instance.ReleaseEverything();
			DXInput.acquireKeyboard();
			return result ?? "";
		}

		private static String askText(String defaultText, bool password, String label)
		{
			String result = null;
			using (ManualResetEventSlim done = new ManualResetEventSlim(false))
			{
				MainActivity.Current.AskText(label, defaultText ?? "", password, text =>
				{
					result = text;
					done.Set();
				});
				done.Wait();
			}
			return result;
		}

		public String receiveInput(String defaultText, bool password)
		{
			return receiveInput(defaultText, password, null);
		}

		public String receiveInput()
		{
			return receiveInput("", false, null);
		}

		public bool inputCanceled
		{
			get { return canceled; }
		}

		public void startWaitCursor()
		{
		}

		public void stopWaitCursor()
		{
		}

		private static void say(String text)
		{
			if (!String.IsNullOrEmpty(text))
				PlatformServices.Speech.SpeakThroughScreenReader(text, true);
		}

		public void startChat(String caption)
		{
			chat.Start();
			chat.MemberActivated = playerMenu;
			endPrivate();
			inChat = true;
			TouchControls.Instance.Chat = this;
			say(caption + ". Double tap to write a message. Swipe right for the chat history and who is here. The back gesture leaves the room.");
		}

		/// <summary>Everyone on the server, as a menu over the room (CTRL+W on a computer).</summary>
		public void ShowWhoIsOnline()
		{
			Messaging.othersForChat(others =>
			{
				if (inChat)
					say(chat.OpenMenu("Players on the server", others.ConvertAll(Messaging.describe), i => playerMenu(others[i].tag, others[i].name)));
			});
		}

		public void ChatKey(int scancode, bool shift)
		{
			// Swiping right and left moves through a menu over the room, as in every other menu.
			if (scancode == ChatPanel.KeyTab && chat.MenuOpen)
				scancode = shift ? ChatPanel.KeyUp : ChatPanel.KeyDown;
			say(chat.Key(scancode, shift, ""));
		}

		public void ChatChoose()
		{
			if (chat.MenuOpen || chat.Current != ChatPanel.Area.message)
			{
				String said = chat.Key(ChatPanel.KeyEnter, false, "");
				if (said != null)
				{
					say(said);
					bool writing;
					lock (privateLock)
						writing = privateName != null;
					if (writing)
						writeMessage();
					return;
				}
			}
			writeMessage();
		}

		private void writeMessage()
		{
			String tag, name;
			lock (privateLock)
			{
				tag = privateTag;
				name = privateName;
			}
			ThreadPool.QueueUserWorkItem(_ =>
			{
				String text = askText("", false, name == null ? "Chat message" : "Private message to " + name);
				endPrivate();
				if (!inChat || String.IsNullOrWhiteSpace(text))
					return;
				if (name != null)
					Messaging.sendFromChat(tag, name, text);
				else
				{
					Client.sendPublicChatMessage(text);
					addToHistory("You say " + text);
				}
			});
		}

		public void ChatBack()
		{
			if (chat.MenuOpen)
			{
				say(chat.Key(ChatPanel.KeyEscape, false, ""));
				return;
			}
			ThreadPool.QueueUserWorkItem(_ =>
			{
				hideChat();
				Client.sendCommand(CSCommon.cmd_leaveChatRoom);
			});
		}

		private String playerMenu(String tag, String name)
		{
			List<Messaging.PlayerAction> actions = Messaging.actions();
			return chat.OpenMenu(name, Messaging.labels(actions, name), i =>
			{
				switch (actions[i])
				{
					case Messaging.PlayerAction.message:
						lock (privateLock)
						{
							privateTag = tag;
							privateName = name;
						}
						chat.GoToMessage();
						return "Private message to " + name;
					case Messaging.PlayerAction.stats:
						Messaging.sayStatsInChat(name);
						return "Getting stats";
					default:
						Messaging.toggleMute(name);
						return "";
				}
			});
		}

		private void endPrivate()
		{
			lock (privateLock)
			{
				privateTag = null;
				privateName = null;
			}
		}

		public void leaveChat()
		{
			hideChat();
		}

		private void hideChat()
		{
			if (!inChat)
				return;
			inChat = false;
			TouchControls.Instance.Chat = null;
			endPrivate();
			chat.Reset();
			Common.repop();
		}

		public void addToHistory(String message)
		{
			if (inChat)
				chat.AddHistory(message);
		}

		public void copyMessage()
		{
			MainActivity.Current?.CopyText(Client.getCurrentMessage() ?? "");
		}

		public void commit(ChatRoomMember[] newMembers)
		{
			List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
			foreach (ChatRoomMember m in newMembers)
				list.Add(new KeyValuePair<string, string>(m.id, m.name));
			chat.SetMembers(list);
		}

		public void add(ChatRoomMember member)
		{
			chat.AddMember(member.id, member.name);
		}

		public void remove(ChatRoomMember member)
		{
			chat.RemoveMember(member.id);
		}
	}

	/// <summary>
	/// Message boxes. With TalkBack paused, a player couldn't read Android's own, so the game speaks them and takes
	/// a double tap for OK or yes, and the back gesture for no.
	/// </summary>
	public sealed class PhoneDesktop : IDesktop
	{
		public void ShowMessage(string text, string caption, MessageKind kind)
		{
			ask(text + " Double tap to go on.");
		}

		public bool AskYesNo(string text, string caption)
		{
			return ask(text + " Double tap for yes, or use the back gesture for no.");
		}

		private static bool ask(string text)
		{
			PhoneInput input = PhoneInput.Instance;
			PhoneSpeech.Instance.SpeakWithVoice(text);
			input.ReleaseEverything();
			input.TryAcquireKeyboard();
			while (true)
			{
				Thread.Sleep(20);
				input.TryPollKeyboard();
				bool yes = input.IsPressed(Key.Return), no = input.IsPressed(Key.Escape);
				if (!yes && !no)
					continue;
				do
				{
					Thread.Sleep(20);
					input.TryPollKeyboard();
				} while (input.IsPressed(Key.Return) || input.IsPressed(Key.Escape));
				return yes;
			}
		}

		public void ProcessEvents()
		{
		}

		public void Exit()
		{
			MainActivity.Quit();
		}
	}
}
