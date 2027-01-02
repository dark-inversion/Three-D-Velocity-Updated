/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;
using System.Collections.Generic;
using System.Threading;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
using BPCSharedComponent.Platform.Sdl;

namespace TDV
{
	/// <summary>
	/// The game window on macOS (SDL3). It does what GUI.cs does on Windows: opens the window, starts
	/// GameFlow on its own thread, and handles text entry and the multiplayer chat room. There is no
	/// text box for a screen reader to read, so typed characters are spoken by the game itself:
	/// backspace says what it removed, and the up or down arrow (or F2) reads the whole line.
	/// In the chat room, TAB and SHIFT+TAB move between the message, the chat history and the list of who is
	/// in the room, as on Windows, and the arrow keys read the history or the list (see ChatPanel).
	/// ENTER on a name in the list offers a private message, their stats or muting them; CTRL+W lists everyone on
	/// the server for the same, and CTRL+R replies to the last private message.
	/// </summary>
	public sealed class SdlGameWindow : IGameWindow
	{
		private readonly SdlWindowHost host;
		private readonly string title;
		private readonly ChatPanel chat = new ChatPanel();
		private volatile bool inChat;
		// Who the message box is sending a private message to, or null for the room.
		private readonly object privateLock = new object();
		private String privateTag, privateName;

		/// <summary>
		/// Opens the window and runs it until the game exits. Call on the main thread.
		/// </summary>
		public static void Run()
		{
			new SdlGameWindow().host.Run();
		}

		private SdlGameWindow()
		{
			title = "Three-D Velocity";
			if (!Common.isValidLicense())
				title += " - Demonstration";
			else
				title += " - registered by " + Common.getLicensedName();
			host = new SdlWindowHost(title);
			host.Speak = text =>
			{
				SapiSpeech.purge();
				SapiSpeech.speak(text);
			};
			host.FocusChanged += focused =>
			{
				if (focused)
					GameFlow.windowActivated();
				else
					GameFlow.windowDeactivated();
			};
			host.CloseRequested += Common.shutdown;
			Common.gameHasFocus = true;
			Common.mainGUI = this;
			Common.guiHandle = host.Handle;
			DSound.initialize(Addendums.File.commonAppPath);
			Common.applySavedVolumes();
			DXInput.DInputInit(host.Handle);
			new Thread(GameFlow.startGame).Start();
		}

		public String receiveInput(String defaultText, bool password)
		{
			return receiveInput(defaultText, password, null);
		}

		public String receiveInput(String defaultText, bool password, String label)
		{
			SapiSpeech.enableJAWSHook();
			DXInput.releaseKeyboard();
			string result = null;
			canceled = false;
			ManualResetEventSlim done = new ManualResetEventSlim(false);
			TextEntry entry = new TextEntry
			{
				Password = password,
				Label = string.IsNullOrEmpty(label) ? "Edit text" : label + (password ? ", secure text" : ", edit text"),
				Enter = text =>
				{
					result = text;
					done.Set();
					return false;
				},
				Escape = () =>
				{
					result = "";
					canceled = true;
					done.Set();
				}
			};
			host.BeginTextEntry(entry, defaultText ?? "");
			done.Wait();
			try { SapiSpeech.disableJAWSHook(); } catch (MissingMethodException) { }
			DXInput.acquireKeyboard();
			while (DXInput.isKeyHeldDown(Key.Escape))
				Thread.Sleep(5);
			return result;
		}

		private volatile bool canceled;

		public bool inputCanceled { get { return canceled; } }

		public String receiveInput()
		{
			return receiveInput("", false);
		}

		// The Mac has no wait cursor to show to a player who can't see it anyway.
		public void startWaitCursor()
		{
		}

		public void stopWaitCursor()
		{
		}

		public void startChat(String caption)
		{
			chat.Start();
			chat.MemberActivated = (id, name) => playerMenu(id, name);
			endPrivate();
			inChat = true;
			host.SetTitle(caption);
			TextEntry entry = new TextEntry
			{
				Enter = text =>
				{
					String tag, name;
					lock (privateLock)
					{
						tag = privateTag;
						name = privateName;
					}
					if (name != null)
					{
						if (text.Trim().Length > 0)
						{
							Messaging.sendFromChat(tag, name, text);
							endPrivate();
						}
						return true;
					}
					if (text.Length > 0)
					{
						Client.sendPublicChatMessage(text);
						addToHistory("You say " + text);
					}
					return true;
				},
				Escape = () =>
				{
					// Like the Leave button on Windows; ThreadPool so the window's loop keeps running.
					ThreadPool.QueueUserWorkItem(_ =>
					{
						while (DXInput.isKeyHeldDown(Key.Escape))
							Thread.Sleep(5);
						hideChat(false);
						Client.sendCommand(CSCommon.cmd_leaveChatRoom);
					});
				},
				KeyPressed = (scancode, shift, line) =>
				{
					// ESCAPE while writing a private message goes back to the room's message instead of leaving.
					if (scancode == ChatPanel.KeyEscape && !chat.MenuOpen && endPrivate())
						return "Private message canceled. Chat message, " + (line.Length == 0 ? "blank" : line);
					return chat.Key(scancode, shift, line);
				},
				ControlKeyPressed = controlKey,
				// Backslash is push-to-talk, so holding it shouldn't also type backslashes ("" = handled, say nothing).
				TextTyped = text => text.IndexOf(VoiceChat.pushToTalkCharacter) >= 0 ? "" : chat.Typed(text),
				Label = "TAB moves between the message, the chat history and who is here. Chat message"
			};
			host.BeginTextEntry(entry, "");
		}

		private const int ScancodeR = 21, ScancodeW = 26;

		private string controlKey(int scancode)
		{
			if (scancode == ScancodeW)
			{
				Messaging.othersForChat(others =>
				{
					List<String> names = others.ConvertAll(Messaging.describe);
					say(chat.OpenMenu("Players on the server", names, i => playerMenu(others[i].tag, others[i].name)));
				});
				return "";
			}
			if (scancode == ScancodeR)
			{
				String name = Messaging.lastSender;
				if (name == null)
					return "Nobody has sent you a private message yet.";
				return startPrivate(Messaging.lastSenderTag, name, "Reply to " + name);
			}
			return null;
		}

		private static void say(String text)
		{
			if (String.IsNullOrEmpty(text))
				return;
			SapiSpeech.purge();
			SapiSpeech.speak(text);
		}

		/// <summary>The menu for one player: message, stats, mute. Returns what to say.</summary>
		private string playerMenu(String tag, String name)
		{
			List<Messaging.PlayerAction> actions = Messaging.actions();
			return chat.OpenMenu(name, Messaging.labels(actions, name), i =>
			{
				switch (actions[i])
				{
					case Messaging.PlayerAction.message:
						return startPrivate(tag, name, "Private message to " + name);
					case Messaging.PlayerAction.stats:
						Messaging.sayStatsInChat(name);
						return "Getting stats";
					default:
						Messaging.toggleMute(name);
						return "";
				}
			});
		}

		private string startPrivate(String tag, String name, String label)
		{
			lock (privateLock)
			{
				privateTag = tag;
				privateName = name;
			}
			chat.GoToMessage();
			return label + ". Type it and press ENTER. ESCAPE goes back to the room's message.";
		}

		/// <summary>Stops writing a private message. Returns true if one was being written.</summary>
		private bool endPrivate()
		{
			lock (privateLock)
			{
				bool was = privateName != null;
				privateTag = null;
				privateName = null;
				return was;
			}
		}

		public void leaveChat()
		{
			hideChat(true);
		}

		private void hideChat(bool endEntry)
		{
			if (!inChat)
				return;
			inChat = false;
			if (endEntry)
				host.EndTextEntry();
			endPrivate();
			chat.Reset();
			host.SetTitle(title);
			Common.repop();
			try { SapiSpeech.disableJAWSHook(); } catch (MissingMethodException) { }
		}

		/// <summary>
		/// Adds a line to the chat history, which TAB reaches in the chat room. Incoming messages are already
		/// spoken by the client as they arrive; the history lets the player read them again.
		/// </summary>
		public void addToHistory(String message)
		{
			if (!inChat)
				return;
			chat.AddHistory(message);
			System.Diagnostics.Trace.WriteLine("Chat: " + message);
		}

		public void copyMessage()
		{
			SdlWindowHost.SetClipboardText(Client.getCurrentMessage());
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
}
