/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added Dec 2026: spectators hear the cockpit of the pilot they watch (cmd_cockpit, see CSCommon).
*/
using System;
using System.IO;

namespace TDVServer
{
	/// <summary>One cmd_cockpit from a game.</summary>
	public sealed class CockpitMessage
	{
		/// <summary>The most bytes one cockpit may carry; a game never sends more (CockpitState.MaxBytes there).</summary>
		public const int MaxBytes = 1024;

		public byte What;
		public String Id;
		public byte[] Data;

		/// <summary>
		/// Reads the arguments after the command. Null for one that only says the game knows the command, or that can't be
		/// used; then the rest of the packet is skipped if it can't be told where the next command starts.
		/// </summary>
		public static CockpitMessage Read(BinaryReader r)
		{
			CockpitMessage m = new CockpitMessage { What = r.ReadByte() };
			switch (m.What)
			{
				case CSCommon.cockpit_hello:
					return null;
				case CSCommon.cockpit_watch:
					m.Id = r.ReadString();
					return m;
				case CSCommon.cockpit_data:
					m.Id = r.ReadString();
					int length = r.ReadUInt16();
					if (length <= MaxBytes && length <= r.BaseStream.Length - r.BaseStream.Position)
					{
						m.Data = r.ReadBytes(length);
						return m;
					}
					break;
			}
			r.BaseStream.Position = r.BaseStream.Length;
			return null;
		}
	}
}
