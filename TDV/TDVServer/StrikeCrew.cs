/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 30 2026 (forum request): allies in co-op strikes. Decides whose game flies the allies and the enemy aircraft
* for everyone, who takes over when that game leaves or its connection stops, and who leads the squad.
*/
using System;
using System.Collections.Generic;
using System.Linq;

namespace TDVServer
{
	/// <summary>
	/// The pilots of a co-op strike with allies, in the order they joined. Two jobs are kept apart: the flyer's game flies
	/// the allies and the enemy aircraft and tells everyone else's; the leader gives the squad its orders. Both start with
	/// the host. Free of networking, so the tests can check it.
	/// </summary>
	public sealed class StrikeCrew
	{
		/// <summary>How often each game is asked to answer, in seconds.</summary>
		public const double PingSeconds = 2;
		/// <summary>A flyer whose game is this far behind hands over, if another game is keeping up, in seconds.</summary>
		public const double HandOverSeconds = 6;
		/// <summary>A game that answers within this can take over, in seconds.</summary>
		public const double KeepsUpSeconds = 3;
		/// <summary>A flyer this far behind is told about it, in seconds.</summary>
		public const double WarnSeconds = 1.5;
		/// <summary>The time between two warnings, in seconds.</summary>
		public const double WarnEverySeconds = 60;
		/// <summary>Connections this close together count as equally steady, in milliseconds. Whoever joined first is chosen.</summary>
		public const double TieMs = 30;

		private sealed class Member
		{
			public string tag;
			public bool phone;
			public bool canCommand = true;
			public double average = -1, jitter; // milliseconds
			public readonly SortedDictionary<int, DateTime> waiting = new SortedDictionary<int, DateTime>(); // pings not answered yet
			public int slow; // answers in a row that came late
		}

		private readonly List<Member> members = new List<Member>(); // in the order they joined
		private int lastPing;
		private DateTime pingedAt = DateTime.MinValue, warnedAt = DateTime.MinValue;

		/// <summary>The tag of the pilot whose game flies the allies and enemy aircraft, or null with nobody left.</summary>
		public string flyer { get; private set; }
		/// <summary>The tag of the pilot who gives the squad its orders, or null.</summary>
		public string leader { get; private set; }
		/// <summary>The tag of the pilot the leader chose to take over, or null.</summary>
		public string second { get; private set; }

		private Member find(string tag)
		{
			return members.Find(m => m.tag == tag);
		}

		/// <summary>A pilot joined. The first is the host, who starts with both jobs.</summary>
		public void add(string tag, bool phone)
		{
			if (find(tag) != null)
				return;
			members.Add(new Member { tag = tag, phone = phone });
			if (members.Count == 1)
				flyer = leader = tag;
			else if (find(leader)?.canCommand != true)
				passLead(); // joined partway, with everyone else down for good
		}

		/// <summary>A pilot left the strike. Their jobs go to others.</summary>
		public void remove(string tag, DateTime now)
		{
			Member gone = find(tag);
			if (gone == null)
				return;
			members.Remove(gone);
			if (second == tag)
				second = null;
			if (leader == tag)
				passLead();
			if (flyer == tag)
				flyer = steadiest(now, Double.MaxValue);
		}

		/// <summary>
		/// Whether a pilot can still lead: false once they are down for good. One waiting to respawn keeps the job, but
		/// can't give orders until they're back.
		/// </summary>
		public void setCanCommand(string tag, bool can)
		{
			Member m = find(tag);
			if (m == null)
				return;
			m.canCommand = can;
			if (leader == tag ? !can : can && (find(leader)?.canCommand ?? false) == false)
				passLead();
		}

		// The leader's choice, or whoever joined first of those who can still lead. If nobody can, it stays as it is.
		private void passLead()
		{
			Member next = members.Find(m => m.tag == second && m.canCommand) ?? members.Find(m => m.canCommand);
			if (next == null)
			{
				if (find(leader) == null)
					leader = null;
				return;
			}
			leader = next.tag;
			if (second == leader)
				second = null;
		}

		/// <summary>The leader chooses who takes over from them, or nobody with an empty tag. False if they may not.</summary>
		public bool chooseSecond(string by, string tag)
		{
			if (by != leader)
				return false;
			if (String.IsNullOrEmpty(tag))
			{
				second = null;
				return true;
			}
			if (tag == by || find(tag) == null)
				return false;
			second = tag;
			return true;
		}

		/// <summary>True when it's time to ask every game for an answer; <paramref name="number"/> is what to send.</summary>
		public bool pingDue(DateTime now, out int number)
		{
			number = lastPing;
			if ((now - pingedAt).TotalSeconds < PingSeconds)
				return false;
			pingedAt = now;
			number = ++lastPing;
			foreach (Member m in members)
				if (m.waiting.Count < 100)
					m.waiting[number] = now;
			return true;
		}

		/// <summary>
		/// A game answered. The answer waits its turn behind everything else that game is sending, so a slow upload shows too.
		/// </summary>
		public void answered(string tag, int number, DateTime now)
		{
			Member m = find(tag);
			if (m == null || !m.waiting.TryGetValue(number, out DateTime sent))
				return;
			foreach (int old in m.waiting.Keys.Where(n => n <= number).ToList())
				m.waiting.Remove(old);
			double ms = Math.Max(0, (now - sent).TotalMilliseconds);
			m.jitter = m.average < 0 ? 0 : m.jitter * 0.75 + Math.Abs(ms - m.average) * 0.25;
			m.average = m.average < 0 ? ms : m.average * 0.75 + ms * 0.25;
			m.slow = ms >= WarnSeconds * 1000 ? m.slow + 1 : 0;
		}

		/// <summary>How far behind a game is, in seconds: how long its oldest unanswered ping has waited.</summary>
		public double secondsBehind(string tag, DateTime now)
		{
			Member m = find(tag);
			return m == null || m.waiting.Count == 0 ? 0 : Math.Max(0, (now - m.waiting.Values.First()).TotalSeconds);
		}

		// Phones only if there's nothing else; then the steadiest connection; then whoever joined first.
		private string steadiest(DateTime now, double mostBehind)
		{
			List<Member> able = members.FindAll(m => m.tag != flyer && secondsBehind(m.tag, now) < mostBehind);
			if (able.Exists(m => secondsBehind(m.tag, now) < KeepsUpSeconds))
				able.RemoveAll(m => secondsBehind(m.tag, now) >= KeepsUpSeconds);
			if (able.Exists(m => !m.phone))
				able.RemoveAll(m => m.phone);
			if (able.Count == 0)
				return null;
			double best = able.Min(m => score(m));
			return able.Find(m => score(m) <= best + TieMs).tag;
		}

		private static double score(Member m)
		{
			return m.average < 0 ? 100000 : m.average + m.jitter; // one that hasn't answered yet comes after those that have
		}

		/// <summary>Hands the flying over if the flyer's game has stopped keeping up and another one is. True if it did.</summary>
		public bool handOverIfStuck(DateTime now)
		{
			Member m = find(flyer);
			if (m == null || secondsBehind(flyer, now) < HandOverSeconds)
				return false;
			string next = steadiest(now, KeepsUpSeconds);
			if (next == null)
				return false;
			flyer = next;
			warnedAt = DateTime.MinValue;
			return true;
		}

		/// <summary>True when the flyer should be told that their connection isn't keeping up; at most once a minute.</summary>
		public bool warnFlyer(DateTime now)
		{
			Member m = find(flyer);
			if (m == null || members.Count < 2 || (m.slow < 3 && secondsBehind(flyer, now) < WarnSeconds + PingSeconds)
				|| (now - warnedAt).TotalSeconds < WarnEverySeconds)
				return false;
			warnedAt = now;
			return true;
		}
	}
}
