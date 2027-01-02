/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Spoken chat room review for the cross-platform port (2026).
* Changes (2026, private messages): ENTER on a name in the list, and a spoken menu the game can open over the room.
*/
using System;
using System.Collections.Generic;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// The multiplayer chat room for a window that has no controls a screen reader can read (macOS, Linux).
	/// It works like the chat room on Windows, where TAB moves between the message box, the chat history and
	/// the list of who is in the room, except that the game speaks everything itself:
	/// TAB and SHIFT+TAB move between the three parts; in the history and the list, the up and down arrows
	/// move one line, HOME and END go to the first and last line, and in the list a letter goes to the next
	/// name starting with it. ENTER on a name tells the game (<see cref="MemberActivated"/>), which can open a
	/// spoken menu over the room (<see cref="OpenMenu"/>): the arrows move through it, ENTER chooses and ESCAPE closes it.
	/// Every method may be called from any thread.
	/// </summary>
	public sealed class ChatPanel
	{
		public enum Area
		{
			message,
			history,
			participants
		}

		// SDL scancodes.
		public const int KeyEnter = 40;
		public const int KeyEscape = 41;
		public const int KeyBackspace = 42;
		public const int KeyTab = 43;
		public const int KeyRight = 79;
		public const int KeyLeft = 80;
		public const int KeyDown = 81;
		public const int KeyUp = 82;
		public const int KeyHome = 74;
		public const int KeyPageUp = 75;
		public const int KeyEnd = 77;
		public const int KeyPageDown = 78;
		public const int KeyPadEnter = 88;

		/// <summary>
		/// Called (outside the panel's lock) when ENTER is pressed on a name in the list, with the member's id and name.
		/// Returns what to say, or null to let the window handle ENTER as usual.
		/// </summary>
		public Func<string, string, string> MemberActivated;

		// The menu over the room, if one is open.
		private string menuTitle;
		private List<string> menuItems;
		private Func<int, string> menuChosen;
		private int menuIndex;

		/// <summary>The most chat lines kept for review.</summary>
		public const int MaxHistory = 500;

		private readonly object sync = new object();
		private readonly List<string> history = new List<string>();
		private readonly List<Member> members = new List<Member>();

		private sealed class Member
		{
			public readonly string Id;
			public readonly string Name;

			public Member(string id, string name)
			{
				Id = id ?? "";
				Name = string.IsNullOrEmpty(name) ? "Unnamed" : name;
			}
		}
		private Area area = Area.message;
		private int historyIndex = -1; // -1: nothing read yet, so the first move starts from the newest line.
		private int memberIndex = 0;

		public Area Current
		{
			get { lock (sync) return area; }
		}

		/// <summary>Empties the history and goes back to the message box, for a new chat room. The list is kept: it's filled before the room opens.</summary>
		public void Start()
		{
			lock (sync)
			{
				history.Clear();
				area = Area.message;
				historyIndex = -1;
			}
		}

		/// <summary>Empties the history and the list, on leaving the room.</summary>
		public void Reset()
		{
			lock (sync)
			{
				history.Clear();
				members.Clear();
				closeMenu();
				area = Area.message;
				historyIndex = -1;
				memberIndex = 0;
			}
		}

		public void AddHistory(string line)
		{
			if (line == null)
				return;
			lock (sync)
			{
				bool atNewest = historyIndex == history.Count - 1;
				history.Add(line);
				if (history.Count > MaxHistory)
				{
					history.RemoveAt(0);
					if (historyIndex > 0)
						historyIndex--;
				}
				// Someone reading the newest line keeps reading the newest line, like a text box that scrolls.
				if (atNewest && historyIndex >= 0)
					historyIndex = history.Count - 1;
			}
		}

		/// <summary>Replaces the list of who is in the room.</summary>
		/// <param name="idsAndNames">Each member's id (which <see cref="RemoveMember"/> takes) and name.</param>
		public void SetMembers(IEnumerable<KeyValuePair<string, string>> idsAndNames)
		{
			lock (sync)
			{
				Member selected = selectedMember();
				members.Clear();
				foreach (KeyValuePair<string, string> m in idsAndNames)
					members.Add(new Member(m.Key, m.Value));
				sortAndKeep(selected);
			}
		}

		public void AddMember(string id, string name)
		{
			lock (sync)
			{
				Member selected = selectedMember();
				members.Add(new Member(id, name));
				sortAndKeep(selected);
			}
		}

		public void RemoveMember(string id)
		{
			lock (sync)
			{
				Member selected = selectedMember();
				int i = members.FindIndex(m => string.Equals(m.Id, id, StringComparison.Ordinal));
				if (i < 0)
					return;
				members.RemoveAt(i);
				if (selected == null || string.Equals(selected.Id, id, StringComparison.Ordinal))
					memberIndex = Math.Min(i, Math.Max(0, members.Count - 1));
				else
					sortAndKeep(selected);
			}
		}

		/// <summary>True while a menu is open over the room.</summary>
		public bool MenuOpen
		{
			get { lock (sync) return menuItems != null; }
		}

		/// <summary>
		/// Opens a spoken menu over the room, replacing any open one. The arrows and first letters move through it,
		/// ENTER calls <paramref name="chosen"/> with the item's index (outside the panel's lock; it returns what to
		/// say) and ESCAPE closes it.
		/// </summary>
		/// <returns>What to say: the title and the first item.</returns>
		public string OpenMenu(string title, IList<string> items, Func<int, string> chosen)
		{
			lock (sync)
			{
				if (items == null || items.Count == 0)
				{
					closeMenu();
					return title + ", empty";
				}
				menuTitle = title ?? "";
				menuItems = new List<string>(items);
				menuChosen = chosen;
				menuIndex = 0;
				return menuTitle + ", menu. " + sayMenuItem() + ". Up and down arrows, ENTER to choose, ESCAPE to close.";
			}
		}

		/// <summary>Goes to the message box (for example to type a private message) and closes any menu.</summary>
		public void GoToMessage()
		{
			lock (sync)
			{
				closeMenu();
				area = Area.message;
			}
		}

		private void closeMenu()
		{
			menuTitle = null;
			menuItems = null;
			menuChosen = null;
			menuIndex = 0;
		}

		private string sayMenuItem()
		{
			return menuItems[menuIndex] + ", " + (menuIndex + 1) + " of " + menuItems.Count;
		}

		/// <summary>Who is in the room, in one sentence.</summary>
		public string MembersSummary()
		{
			lock (sync)
			{
				if (members.Count == 0)
					return "Nobody else is here.";
				return members.Count + " in the room: " + string.Join(", ", members.ConvertAll(m => m.Name));
			}
		}

		/// <summary>
		/// Handles a key pressed in the chat room.
		/// </summary>
		/// <param name="scancode">The SDL scancode.</param>
		/// <param name="shift">True if SHIFT is held.</param>
		/// <param name="message">What is typed in the message box now.</param>
		/// <returns>What to say, or null if the key is not for the panel (the message box handles it).</returns>
		public string Key(int scancode, bool shift, string message)
		{
			Func<int, string> chosen = null;
			int chosenIndex = -1;
			Func<string, string, string> activated = null;
			Member activatedMember = null;
			string said;
			lock (sync)
			{
				if (menuItems != null)
				{
					if (scancode == KeyEnter || scancode == KeyPadEnter)
					{
						chosen = menuChosen;
						chosenIndex = menuIndex;
						closeMenu();
					}
					else
						return menuKey(scancode, message);
				}
				else if (area == Area.participants && (scancode == KeyEnter || scancode == KeyPadEnter) && MemberActivated != null)
				{
					activatedMember = selectedMember();
					if (activatedMember == null)
						return "Nobody else is here.";
					activated = MemberActivated;
				}
				else
					return keyUnlocked(scancode, shift, message);
			}
			// Outside the lock: the game may open another menu or change the list.
			if (chosen != null)
			{
				said = chosen(chosenIndex);
				return said ?? "";
			}
			return activated(activatedMember.Id, activatedMember.Name);
		}

		private string menuKey(int scancode, string message)
		{
			switch (scancode)
			{
				case KeyEscape:
					closeMenu();
					return "Closed. " + describeArea(message);
				case KeyUp:
				case KeyLeft:
					if (menuIndex > 0)
						menuIndex--;
					break;
				case KeyDown:
				case KeyRight:
					if (menuIndex < menuItems.Count - 1)
						menuIndex++;
					break;
				case KeyHome:
				case KeyPageUp:
					menuIndex = 0;
					break;
				case KeyEnd:
				case KeyPageDown:
					menuIndex = menuItems.Count - 1;
					break;
				case KeyTab:
					return menuTitle + " menu. ESCAPE closes it.";
				case KeyBackspace:
					return "";
				default:
					return ""; // The menu has the keyboard until it closes.
			}
			return sayMenuItem();
		}

		// Key's work when no menu is open and ENTER isn't for a name in the list. Call with the lock held.
		private string keyUnlocked(int scancode, bool shift, string message)
		{
			if (scancode == KeyTab)
			{
				int next = ((int)area + (shift ? 2 : 1)) % 3;
				area = (Area)next;
				return describeArea(message);
			}
			if (area != Area.message && scancode == KeyBackspace)
				return ""; // Nothing to delete outside the message box.
			switch (area)
			{
				case Area.history:
					return historyKey(scancode);
				case Area.participants:
					return memberKey(scancode);
				default:
					return null;
			}
		}

		/// <summary>
		/// Handles typed text.
		/// </summary>
		/// <returns>What to say, or null if the text belongs in the message box.</returns>
		public string Typed(string text)
		{
			lock (sync)
			{
				if (menuItems != null)
				{
					if (string.IsNullOrEmpty(text))
						return "";
					for (int step = 1; step <= menuItems.Count; step++)
					{
						int i = (menuIndex + step) % menuItems.Count;
						if (menuItems[i].StartsWith(text, StringComparison.CurrentCultureIgnoreCase))
						{
							menuIndex = i;
							break;
						}
					}
					return sayMenuItem();
				}
				if (area == Area.message || string.IsNullOrEmpty(text))
					return null;
				if (area == Area.history)
					return "Read only. Press TAB to get to the message box.";
				// First-letter search, as in a list box.
				if (members.Count == 0)
					return "Nobody else is here.";
				for (int step = 1; step <= members.Count; step++)
				{
					int i = (memberIndex + step) % members.Count;
					if (members[i].Name.StartsWith(text, StringComparison.CurrentCultureIgnoreCase))
					{
						memberIndex = i;
						return sayMember();
					}
				}
				return sayMember();
			}
		}

		private string describeArea(string message)
		{
			switch (area)
			{
				case Area.history:
					if (history.Count == 0)
						return "Chat history, blank";
					if (historyIndex < 0 || historyIndex >= history.Count)
						historyIndex = history.Count - 1;
					return "Chat history, " + history.Count + (history.Count == 1 ? " line. " : " lines. ") + history[historyIndex];
				case Area.participants:
					if (members.Count == 0)
						return "Participants, list, nobody else is here";
					return "Participants, list, " + sayMember();
				default:
					return "Chat message, " + (string.IsNullOrEmpty(message) ? "blank" : message);
			}
		}

		private string historyKey(int scancode)
		{
			if (history.Count == 0)
				return isReviewKey(scancode) ? "blank" : null;
			if (historyIndex < 0 || historyIndex >= history.Count)
				historyIndex = history.Count - 1;
			switch (scancode)
			{
				case KeyUp:
					if (historyIndex > 0)
						historyIndex--;
					else
						return "Top. " + history[historyIndex];
					break;
				case KeyDown:
					if (historyIndex < history.Count - 1)
						historyIndex++;
					else
						return "Bottom. " + history[historyIndex];
					break;
				case KeyPageUp:
					historyIndex = Math.Max(0, historyIndex - 10);
					break;
				case KeyPageDown:
					historyIndex = Math.Min(history.Count - 1, historyIndex + 10);
					break;
				case KeyHome:
					historyIndex = 0;
					break;
				case KeyEnd:
					historyIndex = history.Count - 1;
					break;
				case KeyLeft:
				case KeyRight:
					break; // Reads the line again.
				default:
					return null;
			}
			return history[historyIndex];
		}

		private string memberKey(int scancode)
		{
			if (members.Count == 0)
				return isReviewKey(scancode) ? "Nobody else is here." : null;
			memberIndex = Math.Max(0, Math.Min(memberIndex, members.Count - 1));
			switch (scancode)
			{
				case KeyUp:
				case KeyLeft:
					if (memberIndex > 0)
						memberIndex--;
					break;
				case KeyDown:
				case KeyRight:
					if (memberIndex < members.Count - 1)
						memberIndex++;
					break;
				case KeyHome:
				case KeyPageUp:
					memberIndex = 0;
					break;
				case KeyEnd:
				case KeyPageDown:
					memberIndex = members.Count - 1;
					break;
				default:
					return null;
			}
			return sayMember();
		}

		private static bool isReviewKey(int scancode)
		{
			return scancode == KeyUp || scancode == KeyDown || scancode == KeyLeft || scancode == KeyRight
				|| scancode == KeyHome || scancode == KeyEnd || scancode == KeyPageUp || scancode == KeyPageDown;
		}

		private string sayMember()
		{
			if (members.Count == 0)
				return "Nobody else is here.";
			memberIndex = Math.Max(0, Math.Min(memberIndex, members.Count - 1));
			return members[memberIndex].Name + ", " + (memberIndex + 1) + " of " + members.Count;
		}

		private Member selectedMember()
		{
			return memberIndex >= 0 && memberIndex < members.Count ? members[memberIndex] : null;
		}

		private void sortAndKeep(Member selected)
		{
			members.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
			int i = selected == null ? -1 : members.IndexOf(selected);
			memberIndex = i >= 0 ? i : Math.Max(0, Math.Min(memberIndex, members.Count - 1));
		}
	}
}
