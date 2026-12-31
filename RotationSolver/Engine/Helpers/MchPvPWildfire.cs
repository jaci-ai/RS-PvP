using ECommons.GameHelpers;
using ECommons.GameFunctions;

namespace RotationSolver.Engine.Helpers;

internal static class MchPvPWildfire
{
	internal const int HitsToDetonate = 4;
	internal const float LimitBreakDelay = 1.75f;
	// Marksman's Spite; limit breaks are not included in RSR's ActionID enum.
	internal const uint MarksmansSpiteId = 29415;

	private static ulong _pendingTarget;
	private static long _pendingUntil;

	// PvP Wildfire on the enemy is status 1323. Param is the number of attack hits landed.
	internal static bool TryGet(IBattleChara? target, out int hits, out float remaining)
	{
		return StatusHelper.TryGetOwnPvPWildfire(target, out hits, out remaining);
	}

	internal static void RecordWildfireUse(ulong targetId)
	{
		_pendingTarget = targetId;
		_pendingUntil = Environment.TickCount64 + 1500;
	}

	internal static bool IsAttackable(IBattleChara? target)
	{
		return target != null && target.IsValid() && !target.IsDead && target.CurrentHp > 0
			&& target.IsTargetable && !target.HasInvincibleStatus();
	}

	internal static bool IsPlayer(IBattleChara? target)
	{
		return target is Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter;
	}

	// Drop far, nearly dead, and (when an enemy player is valid) non-player Wildfire start targets.
	internal static void RestrictStartTargets(List<IBattleChara> targets)
	{
		if (!DataCenter.IsPvP || !Service.Config.MchPvPRestrictWildfireStart || targets.Count == 0)
		{
			return;
		}

		var maxRange = Service.Config.MchPvPWildfireMaxStartRange;
		var minHp = Service.Config.MchPvPWildfireMinStartHp;
		for (var i = targets.Count - 1; i >= 0; i--)
		{
			var candidate = targets[i];
			if (candidate.MaxHp == 0
				|| candidate.DistanceToPlayer() > maxRange
				|| PvPPressure.RawRatio(candidate) <= minHp)
			{
				targets.RemoveAt(i);
			}
		}

		var anyPlayer = false;
		foreach (var candidate in targets)
		{
			if (IsPlayer(candidate))
			{
				anyPlayer = true;
				break;
			}
		}

		if (!anyPlayer)
		{
			return;
		}

		for (var i = targets.Count - 1; i >= 0; i--)
		{
			if (!IsPlayer(targets[i]))
			{
				targets.RemoveAt(i);
			}
		}

		if (Service.Config.PvpDeprioritizeTanks)
		{
			var anyNonTank = false;
			foreach (var candidate in targets)
			{
				if (!PvPKillSecure.IsEnemyTank(candidate))
				{
					anyNonTank = true;
					break;
				}
			}

			if (anyNonTank)
			{
				for (var i = targets.Count - 1; i >= 0; i--)
				{
					if (PvPKillSecure.IsEnemyTank(targets[i]))
					{
						targets.RemoveAt(i);
					}
				}
			}
			else
			{
				for (var i = targets.Count - 1; i >= 0; i--)
				{
					if (!PvPKillSecure.IsTankKillable(targets[i]) && !PvPPressure.IsAttackingPlayer(targets[i]))
					{
						targets.RemoveAt(i);
					}
				}
			}
		}
	}

	internal static bool IsGuarded(IBattleChara target)
	{
		return target.HasStatus(false, StatusID.Guard);
	}

	internal static IBattleChara? FindActiveTarget()
	{
		if (!DataCenter.IsPvP || Player.Object == null || DataCenter.AllTargets == null)
		{
			return null;
		}

		IBattleChara? pending = null;
		var checkPending = _pendingTarget != 0 && Environment.TickCount64 <= _pendingUntil;
		foreach (var target in DataCenter.AllTargets)
		{
			if (target == null || target.GameObjectId == Player.Object.GameObjectId)
			{
				continue;
			}

			if (TryGet(target, out _, out _))
			{
				_pendingTarget = 0;
				return IsAttackable(target) ? target : null;
			}

			if (checkPending && target.GameObjectId == _pendingTarget)
			{
				pending = target;
			}
		}

		return IsAttackable(pending) ? pending : null;
	}

	internal static bool IsLockedAction(uint id)
	{
		// Eagle Eye Shot finishers may leave the Wildfire target to take a kill.
		if ((ActionID)id == ActionID.EagleEyeShotPvP && Service.Config.MchPvPSmartEagleEyeShot)
		{
			return false;
		}

		return id == MarksmansSpiteId || (ActionID)id is ActionID.BlastChargePvP or ActionID.BlazingShotPvP
			or ActionID.ScattergunPvP or ActionID.DrillPvP or ActionID.BioblasterPvP
			or ActionID.AirAnchorPvP or ActionID.ChainSawPvP or ActionID.FullMetalFieldPvP
			or ActionID.EagleEyeShotPvP;
	}

	internal static float RangeDistance(IBattleChara target)
	{
		var player = Player.Object;
		if (player == null)
		{
			return float.MaxValue;
		}

		var distance = target.DistanceToPlayer();
		if (target is Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter)
		{
			distance += player.HitboxRadius;
		}
		return distance;
	}
}
