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
	/// backspace says what it removed, the up or down arrow reads the whole line,
	/// and TAB in the chat room reads who is in the room.
	/// </summary>
	public sealed class SdlGameWindow : IGameWindow
	{
		private readonly SdlWindowHost host;
		private readonly string title;
		private readonly object membersLock = new object();
		private readonly List<ChatRoomMember> members = new List<ChatRoomMember>();
		private volatile bool inChat;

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
			host.Speak = text => {
				SapiSpeech.purge();
				SapiSpeech.speak(text);
			};
			host.FocusChanged += focused => {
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
			DXInput.DInputInit(host.Handle);
			new Thread(GameFlow.startGame).Start();
		}

		public String receiveInput(String defaultText, bool password)
		{
			SapiSpeech.enableJAWSHook();
			DXInput.releaseKeyboard();
			string result = null;
			ManualResetEventSlim done = new ManualResetEventSlim(false);
			TextEntry entry = new TextEntry {
				Password = password,
				Enter = text => {
					result = text;
					done.Set();
					return false;
				},
				Escape = () => {
					result = "";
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
			inChat = true;
			host.SetTitle(caption);
			TextEntry entry = new TextEntry {
				Enter = text => {
					if (text.Length > 0) {
						Client.sendPublicChatMessage(text);
						addToHistory("You say " + text);
					}
					return true;
				},
				Escape = () => {
					// Like the Leave button on Windows; ThreadPool so the window's loop keeps running.
					ThreadPool.QueueUserWorkItem(_ => {
						while (DXInput.isKeyHeldDown(Key.Escape))
							Thread.Sleep(5);
						hideChat(false);
						Client.sendCommand(CSCommon.cmd_leaveChatRoom);
					});
				},
				Tab = sayMembers,
				Label = "Chat message"
			};
			host.BeginTextEntry(entry, "");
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
			lock (membersLock)
				members.Clear();
			host.SetTitle(title);
			Common.repop();
			try { SapiSpeech.disableJAWSHook(); } catch (MissingMethodException) { }
		}

		private void sayMembers()
		{
			string text;
			lock (membersLock) {
				List<string> names = new List<string>();
				foreach (ChatRoomMember m in members)
					names.Add(m.name);
				names.Sort(StringComparer.CurrentCultureIgnoreCase);
				text = names.Count == 0 ? "Nobody else is here." : names.Count + " in the room: " + string.Join(", ", names);
			}
			SapiSpeech.purge();
			SapiSpeech.speak(text);
		}

		/// <summary>
		/// On Windows the chat history is a text box the screen reader can review; incoming messages are
		/// already spoken by the client, so here the history is only written to the trace log.
		/// </summary>
		public void addToHistory(String message)
		{
			if (!inChat)
				return;
			System.Diagnostics.Trace.WriteLine("Chat: " + message);
		}

		public void copyMessage()
		{
			SdlWindowHost.SetClipboardText(Client.getCurrentMessage());
		}

		public void commit(ChatRoomMember[] newMembers)
		{
			lock (membersLock) {
				members.Clear();
				members.AddRange(newMembers);
			}
		}

		public void add(ChatRoomMember member)
		{
			lock (membersLock)
				members.Add(member);
		}

		public void remove(ChatRoomMember member)
		{
			lock (membersLock)
				members.Remove(member);
		}
	}
}
