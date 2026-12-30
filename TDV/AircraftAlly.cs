/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 29 2026 (forum request): allied fighters in offline strike missions: how they fly their orders, and the
* squad menu (S) that gives them.
*/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using BPCSharedComponent.Input;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	public partial class Aircraft
	{
		/// <summary>True for an allied fighter of a strike mission. Set before anything else is, so making its weapons already knows.</summary>
		public readonly bool isAllied = StrikeMission.isCreatingAlly;

		private int allyNumber;
		private SquadOrders.Order allyOrder;
		private float allyCenterX, allyCenterY, allyRadius = SquadOrders.DefaultPatrolMiles;
		private Projector allyLeader; // whom it's forming up on
		private String allyVictim; // kill order: the enemy to destroy
		private SquadOrders.Order orderBeforeKill; // what it goes back to once that is done
		private String allyAttacking; // the enemy it's attacking now
		private bool allyReturning; // on its way back to formation, so it leaves enemies alone
		private bool allyIdle; // it was looking for targets and ran out; it circles where that happened
		private int allyLeg;
		private bool allyBreakingAway; // past a ground target, flying clear before the next run
		private int allyBreakCourse;
		private int allyShotWait; // ticks before the next shot at a ground target
		private bool allySteers; // this file flew the jet this tick, not the combat pilot
		private float allyLastZ;

		/// <summary>The lowest an ally flies on its own account, in feet.</summary>
		public const float AllyFloorFeet = 1500f;
		/// <summary>The height an ally attacks ground targets from, in feet.</summary>
		public const float GroundRunFeet = 3000f;
		/// <summary>Ticks between an ally's missiles at a ground target.</summary>
		private const int GroundShotTicks = 25;

		/// <summary>What this ally was last told to do.</summary>
		public SquadOrders.Order squadOrder
		{
			get { return allyOrder; }
		}

		/// <summary>The id of the enemy this ally is attacking now, or null.</summary>
		public String squadTarget
		{
			get { return allyAttacking; }
		}

		/// <summary>Makes a strike mission's fighter fly this jet, with its weapons, and has its name said with it. The F-16 changes nothing.</summary>
		public void flyJet(Jet j)
		{
			if (j == null || j.isOriginal)
				return;
			applyJet(j);
			weapon.arm();
			weapon.setInfiniteAmmunition();
			jetAnnounced = true;
		}

		/// <summary>Gives a new ally its number and its first order, from where it is now.</summary>
		public void startAsAlly(int number, SquadOrders.Order first, float patrolMiles)
		{
			allyNumber = number;
			allyLastZ = z;
			orderAltitude = z;
			orderPatrolAt(x, y, patrolMiles);
			allyOrder = first;
		}

		private void newSquadOrder(SquadOrders.Order o)
		{
			allyOrder = o;
			allyLeader = null;
			allyVictim = null;
			allyIdle = false;
			allyReturning = false;
			allyLeg = 0;
		}

		/// <summary>Squad order: fly round this point, and attack enemies within 15 miles.</summary>
		public void orderPatrolAt(float atX, float atY, float radius)
		{
			newSquadOrder(SquadOrders.Order.patrol);
			allyCenterX = atX;
			allyCenterY = atY;
			allyRadius = radius;
		}

		/// <summary>Squad order: follow the player or another ally. One already fighting breaks off.</summary>
		public void orderFormUp(Projector leader)
		{
			if (ReferenceEquals(leader, this))
				return;
			newSquadOrder(SquadOrders.Order.formUp);
			allyLeader = leader;
			allyReturning = true;
			allyRadius = SquadOrders.DefaultPatrolMiles;
		}

		/// <summary>The rest of the squad forms up on this ally: it carries on, unless it was following one of them.</summary>
		public void leadSquad()
		{
			if (allyOrder == SquadOrders.Order.formUp && !ReferenceEquals(allyLeader, Mission.player))
				orderPatrolAt(x, y, SquadOrders.DefaultPatrolMiles);
		}

		/// <summary>Squad order: destroy this enemy, then go back to what it was doing.</summary>
		public void orderKill(String victim)
		{
			if (allyOrder != SquadOrders.Order.kill)
				orderBeforeKill = allyOrder;
			allyOrder = SquadOrders.Order.kill;
			allyVictim = victim;
		}

		/// <summary>Squad order: look for ground targets.</summary>
		public void orderSweep()
		{
			newSquadOrder(SquadOrders.Order.seekGround);
		}

		/// <summary>An ally went down. If this one was forming up on it, it patrols there.</summary>
		public void leaderLost(Aircraft leader)
		{
			if (!ReferenceEquals(allyLeader, leader))
				return;
			if (allyOrder == SquadOrders.Order.formUp)
				orderPatrolAt(leader.x, leader.y, SquadOrders.DefaultPatrolMiles);
			else { // it has a kill order now, and goes back to patrolling there after it
				allyLeader = null;
				orderBeforeKill = SquadOrders.Order.patrol;
				allyCenterX = leader.x;
				allyCenterY = leader.y;
				allyRadius = SquadOrders.DefaultPatrolMiles;
			}
		}

		/// <summary>
		/// Flies an ally for this tick. Returns false when it is in a dogfight, which the usual combat pilot flies.
		/// </summary>
		private bool followSquadOrders()
		{
			allySteers = false;
			pilotWantsAfterburner = false;
			if (allyShotWait > 0)
				allyShotWait--;
			if (inSplitS)
				return false;
			if (allyOrder == SquadOrders.Order.kill && !StrikeMission.enemyIsLeft(allyVictim)) {
				allyOrder = orderBeforeKill;
				allyVictim = null;
				allyReturning = allyOrder == SquadOrders.Order.formUp;
			}
			if (allyOrder == SquadOrders.Order.formUp) {
				if (allyLeader == null)
					orderPatrolAt(x, y, SquadOrders.DefaultPatrolMiles);
				else {
					allyCenterX = allyLeader.x;
					allyCenterY = allyLeader.y;
				}
			}
			SquadOrders.Step step = SquadOrders.decide(new SquadOrders.Situation {
				order = allyOrder,
				x = x,
				y = y,
				centerX = allyCenterX,
				centerY = allyCenterY,
				radius = allyRadius,
				leaderFlying = allyLeader != null && !allyLeader.isLanded(),
				attacking = allyAttacking,
				victim = allyVictim,
				returning = allyReturning
			}, StrikeMission.enemyContacts(this));
			allyReturning = step.returning;
			if (step.attack != allyAttacking) {
				allyAttacking = step.attack;
				allyBreakingAway = false;
			}
			if (step.attack != null) {
				if (weapon.lockIndex != step.attack)
					weapon.lockIndex = step.attack;
				if (weapon.isValidLock()) {
					allyIdle = false;
					Projector target = weapon.getLockedTarget();
					if (!(target is Aircraft)) {
						attackOnGround(target);
						return allySteers = true;
					}
					if (Degrees.getDistanceBetween(x, y, target.x, target.y) > 10f) {
						flySquad(Degrees.GetDegreesBetween(x, y, target.x, target.y), target.z, Single.MaxValue);
						return allySteers = true;
					}
					return false;
				}
			}
			if (!weapon.lockIndex.Equals("-"))
				weapon.clearLock();
			allySteers = true;
			if (step.follow && allyLeader != null) {
				float slowest = usesRealisticPilot() ? Math.Max(350f, realisticStallSpeed() * 1.7f) : 350f;
				SquadOrders.Station s = SquadOrders.keepStation(x, y, allyLeader.x, allyLeader.y, allyLeader.direction, allyLeader.getHorizontalSpeed(),
					allyNumber - 1, slowest, m_jet.TopSpeed);
				orderAltitude = allyLeader.z;
				flySquad(s.course, allyLeader.z, s.speed);
				return true;
			}
			if (step.nothingLeft && !allyIdle) {
				allyIdle = true;
				allyCenterX = x;
				allyCenterY = y;
				allyRadius = SquadOrders.DefaultPatrolMiles;
			}
			// Round a square with the center in the middle.
			float cx, cy;
			StrikeOrders.patrolCorner(allyCenterX - allyRadius, allyCenterY - allyRadius, allyRadius * 2f, allyLeg, out cx, out cy);
			if (Degrees.getDistanceBetween(x, y, cx, cy) <= StrikeOrders.CornerReachedMiles) {
				allyLeg = (allyLeg + 1) & 3;
				StrikeOrders.patrolCorner(allyCenterX - allyRadius, allyCenterY - allyRadius, allyRadius * 2f, allyLeg, out cx, out cy);
			}
			bool far = Degrees.getDistanceBetween(x, y, cx, cy) > allyRadius * 2f + 5f;
			flySquad(Degrees.GetDegreesBetween(x, y, cx, cy), Math.Max(orderAltitude, 5000f), far ? Single.MaxValue : 500f);
			return true;
		}

		/// <summary>
		/// A run at something on the ground or at sea: in low toward it, a missile every few seconds while the nose is on it,
		/// then past it and clear before turning back for another.
		/// </summary>
		private void attackOnGround(Projector target)
		{
			float away = Degrees.getDistanceBetween(x, y, target.x, target.y);
			int course = Degrees.GetDegreesBetween(x, y, target.x, target.y);
			if (allyBreakingAway && away >= 5f)
				allyBreakingAway = false;
			else if (!allyBreakingAway && away < 1f) {
				allyBreakingAway = true;
				allyBreakCourse = direction;
			}
			if (allyBreakingAway) {
				flySquad(allyBreakCourse, GroundRunFeet, 600f);
				return;
			}
			flySquad(course, away > 20f ? Math.Max(orderAltitude, GroundRunFeet) : GroundRunFeet, away > 15f ? Single.MaxValue : 500f);
			if (away <= 6f && Degrees.getDifference(direction, course) <= 1 && allyShotWait == 0) {
				allyShotWait = GroundShotTicks;
				gunFireCount = 0;
				weapon.weaponIndex = WeaponTypes.missile;
				actionsArray.Add(Action.fireWeapon);
			}
		}

		/// <summary>flyToward with a speed to hold: the throttle, afterburner and speed brake follow it.</summary>
		private void flySquad(int course, float height, float wantedSpeed)
		{
			flyToward(course, Math.Max(height, AllyFloorFeet));
			actionsArray.RemoveAll(a => a == Action.throttleUp || a == Action.activateAfterburners || a == Action.brake);
			float want = Math.Min(wantedSpeed, m_jet.TopSpeed);
			if (Degrees.getDifference(direction, course) > 45)
				want = Math.Min(want, 600f); // slow enough to turn; at full speed it would circle what it flies to
			float dry = 800f * (isRealisticFlight ? 1f : m_jet.ClassicPower);
			float off = want - speed;
			// Classic flight goes to the speed the engine asks for. With realistic flight the throttle makes thrust, so it's
			// pushed up or pulled back while the speed is off.
			float setting = isRealisticFlight ? 0f : engineSpeed * m_jet.ClassicPower;
			bool more = isRealisticFlight ? off > 10f : setting < want - 15f;
			bool less = isRealisticFlight ? off < -10f : setting > want + 15f;
			pilotWantsAfterburner = m_jet.HasAfterburner && (isRealisticFlight ? off > 60f : want > dry && more);
			if (more)
				actionsArray.Add(Action.throttleUp);
			else if (less)
				actionsArray.Add(Action.throttleDown);
			if (pilotWantsAfterburner)
				actionsArray.Add(Action.activateAfterburners);
			if (off < -80f)
				actionsArray.Add(Action.brake);
		}

		/// <summary>
		/// Pulls an ally up when it's about to fly into the ground, as it can when it chases something low: the combat pilot
		/// only looks at its target's height.
		/// </summary>
		private void keepAllyClearOfGround()
		{
			float sink = (allyLastZ - z) / Common.interval; // feet per second
			allyLastZ = z;
			if (isOnRunway || z - Math.Max(0f, sink) * 5f > AllyFloorFeet)
				return;
			bool inverted = facingState == FacingState.inverted;
			Action down = inverted ? Action.ascend : Action.descend, up = inverted ? Action.descend : Action.ascend;
			actionsArray.RemoveAll(a => a == down || a == Action.splitS || a == Action.level);
			if (!actionsArray.Contains(up))
				actionsArray.Add(up);
		}

		/// <summary>The squad menu (S): orders for every ally at once. The game waits while it's open.</summary>
		private void squadMenu()
		{
			if (!Options.isStrikeMission)
				return; // the key does nothing in other games
			if (StrikeMission.isOnline) {
				speakInCockpit("Allied fighters don't fly in co-op strikes yet, so there's no squad to command.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			if (!StrikeMission.hasAllies) {
				speakInCockpit(StrikeMission.current != null && StrikeMission.current.allyCount > 0 ? "You have no allies left." : "This mission has no allied fighters to command.",
					SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			pauseInput();
			Interaction.stopAndMute(false);
			String said = null;
			try {
				List<Aircraft> squad = StrikeMission.livingAllies();
				int at = 0;
				while (said == null) {
					at = Common.GenerateMenu($"Squad menu. {(squad.Count == 1 ? "1 ally" : squad.Count + " allies")}.", new[] {
						"Form up: follow you or another ally, and only fight back",
						"Kill order: all attack one target",
						"Patrol a sector",
						"Ground sweep: find and destroy SAM batteries, guard towers, radar stations and tanks"
					}, at);
					if (at < 0)
						return;
					said = at == 0 ? squadFormUp(squad) : at == 1 ? squadKill(squad) : at == 2 ? squadPatrol(squad) : squadSweep(squad);
				}
			} finally {
				while (DXInput.isKeyHeldDown(Key.Escape) || DXInput.isKeyHeldDown(Key.Return) || DXInput.isJSButtonHeldDown())
					Thread.Sleep(10);
				Interaction.resumeAndUnmute();
				resumeInput();
				if (said != null)
					speakInCockpit(said, SapiSpeech.SpeakFlag.interruptable);
			}
		}

		// Each asks for the rest of an order and gives it. They return what to say, or null to go back to the squad menu.

		private String squadFormUp(List<Aircraft> squad)
		{
			Aircraft on = null;
			if (squad.Count > 1) {
				List<String> items = new List<String> { "You, the squad leader" };
				foreach (Aircraft a in squad)
					items.Add(Common.spokenNameOf(a));
				int who = Common.GenerateMenu("Form up on whom?", items.ToArray());
				if (who < 0)
					return null;
				on = who == 0 ? null : squad[who - 1];
			}
			on?.leadSquad();
			foreach (Aircraft a in squad)
				a.orderFormUp(on ?? (Projector)this);
			int n = on == null ? squad.Count : squad.Count - 1;
			return SquadOrders.alliesAre(n) + " forming up on " + (on == null ? "you" : Common.spokenNameOf(on))
				+ (on == null && isLanded() ? ". They'll circle here until you take off." : ".");
		}

		private String squadKill(List<Aircraft> squad)
		{
			List<Projector> targets = StrikeMission.enemiesNearestFirst(x, y);
			if (targets.Count == 0)
				return "There are no enemies in the area now.";
			int at = 0;
			String[] items = new String[targets.Count];
			for (int i = 0; i < items.Length; i++) {
				if (weapon.isValidLock() && ReferenceEquals(weapon.getLockedTarget(), targets[i]))
					at = i; // the one the player has locked on to
				items[i] = LockFilters.numbered(i, Common.spokenNameOf(targets[i]) + ", course " + Degrees.GetDegreesBetween(x, y, targets[i].x, targets[i].y)
					+ ", " + StrikeEditorPresets.miles((float)Math.Round(Degrees.getDistanceBetween(x, y, targets[i].x, targets[i].y), 1)));
			}
			int c = Common.GenerateMenu("Attack which target?", items, at);
			if (c < 0)
				return null;
			foreach (Aircraft a in squad)
				a.orderKill(targets[c].id);
			return SquadOrders.alliesAre(squad.Count) + " attacking " + Common.spokenNameOf(targets[c]) + ".";
		}

		private String squadPatrol(List<Aircraft> squad)
		{
			String typed = null;
			if (PhoneEditing.on && !PhoneEditing.pickSector(out typed))
				return null;
			if (typed == null) {
				SapiSpeech.speak("Type the sector to patrol, such as C12.", SapiSpeech.SpeakFlag.interruptable);
				typed = Common.mainGUI.receiveInput("", false, "Sector to patrol, such as C12");
				if (typed == null || Common.mainGUI.inputCanceled || typed.Trim().Length == 0)
					return null;
			}
			StrikeMissionSpec.Placement where = new StrikeMissionSpec.Placement();
			float cx, cy;
			if (!where.setSector(typed) || !SectorMath.tryParseCenter(where.sector, out cx, out cy)) {
				SapiSpeech.speak(typed.Trim() + " isn't a sector on the map.", SapiSpeech.SpeakFlag.interruptable);
				return null;
			}
			int r = Common.GenerateMenu("How far around it?", Array.ConvertAll(StrikeEditorPresets.AllyPatrols, StrikeEditorPresets.miles));
			if (r < 0)
				return null;
			foreach (Aircraft a in squad)
				a.orderPatrolAt(cx, cy, StrikeEditorPresets.AllyPatrols[r]);
			return SquadOrders.alliesAre(squad.Count) + " patrolling " + StrikeEditorPresets.miles(StrikeEditorPresets.AllyPatrols[r])
				+ " around sector " + StrikeMissionSpec.sectorSpoken(where.sector) + ".";
		}

		private String squadSweep(List<Aircraft> squad)
		{
			int n = StrikeMission.groundTargetsLeft();
			if (n == 0)
				return "There are no ground targets in the area now.";
			foreach (Aircraft a in squad)
				a.orderSweep();
			return SquadOrders.alliesAre(squad.Count) + " sweeping for ground targets. " + (n == 1 ? "There is 1." : "There are " + n.ToString(CultureInfo.InvariantCulture) + ".");
		}
	}
}
