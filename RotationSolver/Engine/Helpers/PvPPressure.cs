using Dalamud.Game.ClientState.Objects.SubKinds;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using ECommons.Hooks.ActionEffectTypes;
using ECommons.Logging;

namespace RotationSolver.Engine.Helpers;

// Tracks who is attacking whom in PvP and how fast each player's HP is falling.
internal static class PvPPressure
{
	private const long AttackerWindowMs = 2000;
	private const long DropWindowMs = 2000;
	private const long InFlightWindowMs = 1300;
	private const long PlayerAttackWindowMs = 3000;
	private const long IncomingLimitBreakMs = 1400;
	private const byte StartComboMarker = 0x1B;

	private sealed class Entry
	{
		public readonly Dictionary<ulong, long> Attackers = [];
		public readonly Dictionary<ulong, (long Tick, float EstDrop)> InFlight = [];
		public readonly List<(long Tick, float Ratio)> Samples = [];
		public ulong LimitBreakSource;
		public long LimitBreakTick = long.MinValue / 2;
	}

	private static readonly Dictionary<ulong, Entry> _entries = [];
	private static long _lastSample;
	private static long _threatUntil;
	private static bool _errorLogged;

	internal static float RawRatio(IBattleChara? c)
	{
		return c == null || c.MaxHp == 0 ? 0f : (float)c.CurrentHp / c.MaxHp;
	}

	internal static bool IsAlive(IBattleChara? c)
	{
		return c != null && c.IsValid() && !c.IsDead && c.CurrentHp > 0 && c.MaxHp > 0 && c.IsTargetable;
	}

	private static Entry Get(ulong id)
	{
		if (!_entries.TryGetValue(id, out var e))
		{
			if (_entries.Count > 256)
			{
				_entries.Clear();
			}
			e = new Entry();
			_entries[id] = e;
		}
		return e;
	}

	internal static void Record(ActionEffectSet set)
	{
		try
		{
			if (!DataCenter.IsPvP || set.Action is not { } action || set.Source == null)
			{
				return;
			}

			var source = set.Source.GameObjectId;
			var now = Environment.TickCount64;
			var friendlyOnly = (action.CanTargetAlly || action.CanTargetParty) && !action.CanTargetHostile;
			var hostileLimitBreak = action.ActionCategory.RowId == (uint)ActionCate.LimitBreak_15 && action.CanTargetHostile
				&& action.RowId != MchPvPWildfire.MarksmansSpiteId;
			foreach (var effect in set.TargetEffects)
			{
				var target = effect.TargetID;
				if (target == source || target == 0 || target >= 0x40000000)
				{
					continue;
				}

				// Other hostile limit breaks (Meteodrive, Seiton Tenchu, Zantetsuken...) announce themselves with an empty effect.
				if (hostileLimitBreak && (byte)effect[0].type == 0 && target == Player.Object?.GameObjectId)
				{
					_threatUntil = now + 2000;
				}

				var canHostile = action.CanTargetHostile && !friendlyOnly;
				var hasDmg = false;
				var hasStart = false;
				var hasDebuff = false;
				var isEmpty = true;
				for (var i = 0; i < 8; i++)
				{
					var type = (byte)effect[i].type;
					if (type != 0)
					{
						isEmpty = false;
					}
					if (type is 3 or 5 or 6)
					{
						hasDmg = true;
					}
					else if (type == StartComboMarker && !friendlyOnly)
					{
						hasStart = true;
					}
					else if (type is 0x0E or 0x0F && canHostile)
					{
						hasDebuff = true;
					}
				}

				var attack = hasDmg || hasStart || hasDebuff || (isEmpty && canHostile);
				if (!attack)
				{
					continue;
				}

				var e = Get(target);
				e.Attackers[source] = now;
				if (hasDmg)
				{
					e.InFlight.Remove(source);
				}
				else if ((isEmpty && canHostile) || hasStart)
				{
					var est = action.ActionCategory.RowId == (uint)ActionCate.LimitBreak_15 ? 0.45f : 0.10f;
					e.InFlight[source] = (now, est);
				}
				if (action.RowId == MchPvPWildfire.MarksmansSpiteId && (byte)effect[0].type == StartComboMarker && effect[1].type == 0)
				{
					e.LimitBreakSource = source;
					e.LimitBreakTick = now;
				}
			}
		}
		catch (Exception ex)
		{
			if (!_errorLogged)
			{
				_errorLogged = true;
				PluginLog.Error($"[PvPPressure] {ex}");
			}
		}
	}

	internal static void Update()
	{
		if (!DataCenter.IsPvP)
		{
			_threatUntil = 0;
			if (_entries.Count > 0)
			{
				_entries.Clear();
			}
			return;
		}

		var now = Environment.TickCount64;
		if (now - _lastSample < 50)
		{
			return;
		}
		_lastSample = now;

		var actionSheet = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Action>();
		foreach (var obj in Svc.Objects)
		{
			if (obj is IPlayerCharacter pc && pc.MaxHp > 0)
			{
				Sample(pc, now);
				if (pc.IsCasting && pc.CastTargetObjectId != 0 && pc.CastTargetObjectId != pc.GameObjectId
					&& pc.CastTargetObjectId < 0x40000000 && actionSheet != null)
				{
					var castAction = actionSheet.GetRowOrDefault(pc.CastActionId);
					if (castAction is { CanTargetHostile: true })
					{
						var ce = Get(pc.CastTargetObjectId);
						ce.Attackers[pc.GameObjectId] = now;
						if (!ce.InFlight.TryGetValue(pc.GameObjectId, out var prev) || now - prev.Tick > InFlightWindowMs)
						{
							ce.InFlight[pc.GameObjectId] = (now, 0.10f);
						}
					}
				}
			}
		}
	}

	private static Entry Sample(IBattleChara c, long now)
	{
		var e = Get(c.GameObjectId);
		var ratio = RawRatio(c);
		if (ratio <= 0f)
		{
			e.Samples.Clear();
			e.Attackers.Clear();
			e.InFlight.Clear();
			return e;
		}

		var drop = 0;
		while (drop < e.Samples.Count && now - e.Samples[drop].Tick > DropWindowMs)
		{
			drop++;
		}
		if (drop > 0)
		{
			e.Samples.RemoveRange(0, drop);
		}
		if (e.Samples.Count == 0 || now - e.Samples[^1].Tick >= 40)
		{
			e.Samples.Add((now, ratio));
		}
		return e;
	}

	// Distinct attackers other than 'exclude' that hit this target in the last 2 seconds.
	internal static int Attackers(IBattleChara c, ulong exclude)
	{
		if (!_entries.TryGetValue(c.GameObjectId, out var e))
		{
			return 0;
		}

		var now = Environment.TickCount64;
		var count = 0;
		foreach (var (source, tick) in e.Attackers)
		{
			if (source != exclude && now - tick <= AttackerWindowMs)
			{
				count++;
			}
		}
		return count;
	}

	internal static float RecentDrop(IBattleChara c, long windowMs = 1500)
	{
		var now = Environment.TickCount64;
		var e = Sample(c, now);
		var ratio = RawRatio(c);
		var peak = ratio;
		foreach (var (tick, r) in e.Samples)
		{
			if (now - tick <= windowMs && r > peak)
			{
				peak = r;
			}
		}
		return peak - ratio;
	}

	internal static float InFlightDrop(IBattleChara c, long windowMs = InFlightWindowMs)
	{
		if (!_entries.TryGetValue(c.GameObjectId, out var e) || e.InFlight.Count == 0)
		{
			return 0f;
		}

		var now = Environment.TickCount64;
		var total = 0f;
		foreach (var (_, (tick, est)) in e.InFlight)
		{
			if (now - tick <= windowMs)
			{
				total += est;
			}
		}
		return total;
	}

	internal static bool IsAttackingPlayer(IBattleChara? attacker)
	{
		var player = Player.Object;
		if (attacker == null || player == null)
		{
			return false;
		}

		if (attacker.TargetObjectId == player.GameObjectId)
		{
			return true;
		}

		return _entries.TryGetValue(player.GameObjectId, out var pe)
			&& pe.Attackers.TryGetValue(attacker.GameObjectId, out var tick)
			&& Environment.TickCount64 - tick <= PlayerAttackWindowMs;
	}

	internal static bool HasIncomingLimitBreak(IBattleChara c, ulong exclude)
	{
		return _entries.TryGetValue(c.GameObjectId, out var e)
			&& e.LimitBreakSource != exclude
			&& Environment.TickCount64 - e.LimitBreakTick <= IncomingLimitBreakMs;
	}

	// Any enemy limit break on its way to the local player.
	internal static bool IsLimitBreakIncomingOnPlayer(IBattleChara player)
	{
		return HasIncomingLimitBreak(player, player.GameObjectId) || Environment.TickCount64 < _threatUntil;
	}
}

internal static class MchPvPLimitBreak
{
	// Marksman's Spite lands about 1.34s after it is fired.
	private const float DropWeight = 0.85f;
	private const float IdealProjectedHp = 0.40f;

	private static long _usedUntil;
	private static long _firstFail;
	private static long _backoffUntil;
	private static long _lastCancel;
	private static uint _urgentId;

	// Firing Marksman's Spite locks the player out of other actions for about 3 seconds.
	internal static bool ShouldHold()
	{
		if (!DataCenter.IsPvP || !Service.Config.MchPvPHoldLimitBreakUnderPressure)
		{
			return false;
		}

		var player = Player.Object;
		if (player == null)
		{
			return false;
		}

		return PvPPressure.IsLimitBreakIncomingOnPlayer(player)
			|| PvPPressure.Attackers(player, player.GameObjectId) >= Service.Config.MchPvPHoldLimitBreakAttackers;
	}

	internal static bool PriorityReady
	{
		get
		{
			var now = Environment.TickCount64;
			return DataCenter.IsPvP && Service.Config.MchPvPLimitBreakPriority && now >= _usedUntil && now >= _backoffUntil;
		}
	}

	// Marks the action chosen by the priority path (the limit break, or Bravery right before it).
	internal static void SetUrgent(uint id)
	{
		_urgentId = id;
	}

	internal static bool IsUrgent(IAction? action)
	{
		return action != null && _urgentId != 0 && action.ID == _urgentId && PriorityReady;
	}

	internal static void OnUse(bool used)
	{
		var now = Environment.TickCount64;
		if (used)
		{
			_usedUntil = now + 1000;
			_firstFail = 0;
		}
		else if (_firstFail == 0 || now - _firstFail > 3000)
		{
			_firstFail = now;
		}
		else if (now - _firstFail > 700)
		{
			// Don't let a limit break the game keeps refusing block the rest of the rotation.
			_firstFail = 0;
			_backoffUntil = now + 1500;
		}
	}

	internal static unsafe bool TryBeginCastCancel()
	{
		var now = Environment.TickCount64;
		var am = ActionManager.Instance();
		if (now - _lastCancel < 2000 || am == null)
		{
			return false;
		}

		var status = (ActionStatus)am->GetActionStatus(ActionType.Action, MchPvPWildfire.MarksmansSpiteId);
		if (Array.IndexOf(ConfigurationHelper.BadStatus, status) >= 0)
		{
			return false;
		}

		_lastCancel = now;
		return true;
	}

	internal static float Projected(IBattleChara t)
	{
		return PvPPressure.RawRatio(t) - (DropWeight * PvPPressure.RecentDrop(t, 1500)) - PvPPressure.InFlightDrop(t, 1300);
	}

	internal static bool IsValidTarget(IBattleChara? t)
	{
		if (t == null || !PvPPressure.IsAlive(t) || !MchPvPWildfire.IsAttackable(t) || MchPvPWildfire.IsGuarded(t) || PvPChiten.ShouldAvoid(t))
		{
			return false;
		}

		if (PvPKillSecure.LimitBreakPlayersOnly && !MchPvPWildfire.IsPlayer(t))
		{
			return false;
		}

		if (Service.Config.PvpDeprioritizeTanks && PvPKillSecure.IsEnemyTank(t)
			&& !PvPKillSecure.IsTankLimitBreakKillable(t))
		{
			return false;
		}

		// Hard cap for every path, including the re-check right before firing.
		if (PvPPressure.RawRatio(t) > Service.Config.MchPvPLimitBreakThreshold)
		{
			return false;
		}

		// Don't spend the limit break on someone our own Eagle Eye Shot just hit.
		if (MchPvPEagleEye.WasUsedOnRecently(t))
		{
			return false;
		}

		if (Service.Config.MchPvPLimitBreakMinimumHp && PvPPressure.RawRatio(t) < Service.Config.MchPvPLimitBreakFloorHp)
		{
			return false;
		}

		if (Service.Config.MchPvPLimitBreakSkipDoomed)
		{
			var me = Player.Object?.GameObjectId ?? 0;
			if (Projected(t) < Service.Config.MchPvPLimitBreakMinProjectedHp
				|| PvPPressure.Attackers(t, me) >= Service.Config.MchPvPLimitBreakMaxAttackers
				|| PvPPressure.HasIncomingLimitBreak(t, me))
			{
				return false;
			}
		}

		return true;
	}

	// Pick the target whose HP when the shot lands is closest to a clean kill, instead of the lowest HP now.
	internal static IBattleChara? Pick(List<IBattleChara> targets)
	{
		IBattleChara? best = null;
		var bestScore = float.MaxValue;
		foreach (var t in targets)
		{
			if (!IsValidTarget(t))
			{
				continue;
			}

			var score = Math.Abs(Projected(t) - IdealProjectedHp);
			if (score < bestScore)
			{
				bestScore = score;
				best = t;
			}
		}
		return best;
	}
}

internal static class MchPvPEagleEye
{
	// How far above finisher HP an enemy must be before optional Wildfire use is allowed.
	private const float SoonMargin = 0.20f;

	internal static bool IsAlive(IBattleChara? t)
	{
		return t != null && PvPPressure.IsAlive(t) && MchPvPWildfire.IsAttackable(t) && !PvPChiten.ShouldAvoid(t);
	}

	private const float EagleEyeDropWeight = 0.50f;
	private const float EagleEyeDeadCutoff = -0.15f;

	private static long _usedUntil;
	private static long _firstFail;
	private static long _backoffUntil;
	private static long _lastCancel;
	private static uint _urgentId;

	internal static bool PriorityReady
	{
		get
		{
			var now = Environment.TickCount64;
			return DataCenter.IsPvP && Service.Config.MchPvPSmartEagleEyeShot && now >= _usedUntil && now >= _backoffUntil;
		}
	}

	internal static void SetUrgent(uint id)
	{
		_urgentId = id;
	}

	internal static bool IsUrgent(IAction? action)
	{
		return action != null && _urgentId != 0 && action.ID == _urgentId && PriorityReady;
	}

	internal static void OnUse(bool used)
	{
		var now = Environment.TickCount64;
		if (used)
		{
			_usedUntil = now + 800;
			_firstFail = 0;
		}
		else if (_firstFail == 0 || now - _firstFail > 2500)
		{
			_firstFail = now;
		}
		else if (now - _firstFail > 600)
		{
			_firstFail = 0;
			_backoffUntil = now + 1200;
		}
	}

	internal static unsafe bool TryBeginCastCancel()
	{
		var now = Environment.TickCount64;
		var am = ActionManager.Instance();
		if (now - _lastCancel < 1500 || am == null)
		{
			return false;
		}

		var status = (ActionStatus)am->GetActionStatus(ActionType.Action, (uint)ActionID.EagleEyeShotPvP);
		if (Array.IndexOf(ConfigurationHelper.BadStatus, status) >= 0)
		{
			return false;
		}

		_lastCancel = now;
		return true;
	}

	// Eagle Eye Shot lands ~0.62s after it is fired.
	internal static float Projected(IBattleChara t)
	{
		return PvPPressure.RawRatio(t) - (EagleEyeDropWeight * PvPPressure.RecentDrop(t, 1000)) - PvPPressure.InFlightDrop(t, 1000);
	}

	internal static bool IsDoomedBeforeLanding(IBattleChara t)
	{
		return Projected(t) <= EagleEyeDeadCutoff;
	}

	// Focused targets are welcome: taking the kill from other attackers is intended.
	// Only skip targets already predicted dead before the ~0.62s landing.
	// Dec 29 behavior (7.5.8.39): a living enemy player at or below the finisher HP is a finisher.
	// Do not skip targets predicted to die before the shot lands; Jaci wants the attempt.
	internal static bool IsFinisher(IBattleChara? t)
	{
		return IsAlive(t) && MchPvPWildfire.IsPlayer(t)
			&& PvPPressure.RawRatio(t) <= Service.Config.MchPvPEagleEyeFinisherHp;
	}

	internal static IBattleChara? Pick(List<IBattleChara> targets)
	{
		IBattleChara? best = null;
		foreach (var t in targets)
		{
			if (IsAlive(t) && (best == null || t.CurrentHp < best.CurrentHp))
			{
				best = t;
			}
		}
		return best;
	}

	// Last enemy the local player used Eagle Eye Shot on, and when. Its damage may not show in HP yet.
	private static ulong _lastTarget;
	private static long _lastTick = long.MinValue / 2;
	private const long RecentUseMs = 1000;

	internal static void RecordUse(ulong targetId, bool fromEffect = false)
	{
		if (targetId == 0 || targetId == Player.Object?.GameObjectId)
		{
			return;
		}

		// The effect packet arrives after the use; don't restart the 1s window for a use already recorded.
		if (fromEffect && targetId == _lastTarget && Environment.TickCount64 - _lastTick <= 2000)
		{
			return;
		}

		_lastTarget = targetId;
		_lastTick = Environment.TickCount64;
	}

	internal static bool WasUsedOnRecently(IBattleChara t)
	{
		return _lastTarget != 0 && t.GameObjectId == _lastTarget && Environment.TickCount64 - _lastTick <= RecentUseMs;
	}

	internal static bool IsFinisherLikelySoon(float range)
	{
		var limit = Service.Config.MchPvPEagleEyeFinisherHp + SoonMargin;
		foreach (var t in DataCenter.AllHostileTargets)
		{
			if (t != null && MchPvPWildfire.IsPlayer(t) && t.CurrentHp > 0 && PvPPressure.RawRatio(t) <= limit
				&& MchPvPWildfire.RangeDistance(t) <= range)
			{
				return true;
			}
		}
		return false;
	}
}
