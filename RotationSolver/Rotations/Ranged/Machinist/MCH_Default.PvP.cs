using RotationSolver.Engine.Helpers;

namespace RotationSolver.Rotations.Ranged.Machinist;

[Rotation("Default PVP", CombatType.PvP, GameVersion = "7.58", RotationType = RotationType.Reborn)]
[SourceCode(Path = "main/Rotations/Ranged/Machinist/MCH_Default.PvP.cs")]

public sealed class MCH_DefaultPvP : MachinistRotation
{
	#region Configurations
	#endregion

	#region oGCDs
	protected override bool EmergencyAbility(IAction nextGCD, out IAction? action)
	{
		// If the LB is evaluated as a GCD, weave Bravery here when that LB is the next GCD.
		if (SaveBraveryForLimitBreak && nextGCD != null && nextGCD.ID == MchPvPWildfire.MarksmansSpiteId
			&& !HasActiveBravery()
			&& BraveryPvP.CanUse(out action, usedUp: true, targetOverride: TargetType.Self))
		{
			return true;
		}

		if (InCombat && !SaveBraveryForLimitBreak && BraveryPvP.CanUse(out action))
		{
			return true;
		}

		if (InCombat && DervishPvP.CanUse(out action))
		{
			return true;
		}

		return base.EmergencyAbility(nextGCD!, out action);
	}

	private static bool SaveBraveryForLimitBreak => Service.Config.AutoUsePvPLimitBreak && Service.Config.MchPvPBraveryBeforeLimitBreak;

	private static bool IsVulnerable(IBattleChara t)
	{
		return t.MaxHp > 0 && MchPvPWildfire.IsAttackable(t) && !MchPvPWildfire.IsGuarded(t);
	}

	private static bool IsLimitBreakPlayerAllowed(IBattleChara t)
	{
		return !PvPKillSecure.LimitBreakPlayersOnly || MchPvPWildfire.IsPlayer(t);
	}

	private static bool AboveLimitBreakFloor(IBattleChara t)
	{
		return !DataCenter.IsPvP || !Service.Config.MchPvPLimitBreakMinimumHp
			|| t.GetHealthRatio() >= Service.Config.MchPvPLimitBreakMinHp;
	}

	private bool TryUsePvPLimitBreak(bool isGcdPass, out IAction? action)
	{
		action = null;
		if (!Service.Config.AutoUsePvPLimitBreak || LimitBreakPvP == null || LimitBreakPvP.Info.IsRealGCD != isGcdPass)
		{
			return false;
		}

		var wildfire = MchPvPWildfire.FindActiveTarget();
		var found = false;
		if (Service.Config.MchPvPWildfireLimitBreak && wildfire != null
			&& MchPvPWildfire.TryGet(wildfire, out var hits, out var remaining)
			&& hits >= MchPvPWildfire.HitsToDetonate - 2
			&& remaining >= MchPvPWildfire.LimitBreakDelay)
		{
			var id = wildfire.GameObjectId;
			var cap = Math.Max(Service.Config.MchPvPWildfireLimitBreakCap, Service.Config.MchPvPLimitBreakThreshold);
			found = LimitBreakPvP.CanUse(
				out action,
				usedUp: true,
				targetOverride: TargetType.LowHPPercent,
				targetFilter: t => t.GameObjectId == id && IsVulnerable(t) && IsLimitBreakPlayerAllowed(t) && AboveLimitBreakFloor(t) && t.GetHealthRatio() <= cap);
		}

		// While building Wildfire, hold the LB briefly for the finisher unless the target is already near death.
		if (!found && Service.Config.MchPvPWildfireLimitBreak && wildfire != null
			&& MchPvPWildfire.TryGet(wildfire, out var currentHits, out var currentRemaining)
			&& currentHits < MchPvPWildfire.HitsToDetonate - 2
			&& currentRemaining >= 4f
			&& wildfire.GetHealthRatio() > Service.Config.PvPKillPriorityThreshold)
		{
			var holdId = wildfire.GameObjectId;
			var holdThreshold = Service.Config.MchPvPLimitBreakThreshold;
			found = LimitBreakPvP.CanUse(
				out action,
				usedUp: true,
				targetOverride: TargetType.LowHPPercent,
				targetFilter: t => t.GameObjectId != holdId && IsVulnerable(t) && IsLimitBreakPlayerAllowed(t) && AboveLimitBreakFloor(t) && t.GetHealthRatio() <= holdThreshold);
		}
		else if (!found)
		{
			var threshold = Service.Config.MchPvPLimitBreakThreshold;
			found = LimitBreakPvP.CanUse(
				out action,
				usedUp: true,
				targetOverride: TargetType.LowHPPercent,
				targetFilter: t => IsVulnerable(t) && IsLimitBreakPlayerAllowed(t) && AboveLimitBreakFloor(t) && t.GetHealthRatio() <= threshold);
		}

		if (!found)
		{
			action = null;
			return false;
		}

		if (!isGcdPass && SaveBraveryForLimitBreak && !HasActiveBravery()
			&& BraveryPvP.CanUse(out var bravery, usedUp: true, targetOverride: TargetType.Self))
		{
			action = bravery;
			return true;
		}

		return true;
	}

	private static bool HasActiveBravery()
	{
		return StatusHelper.PlayerHasStatus(false, StatusID.Bravery);
	}

	private static bool IsEagleEyePlayerAllowed(IBattleChara t)
	{
		return !DataCenter.IsPvP || !Service.Config.MchPvPEagleEyePlayersOnly || MchPvPWildfire.IsPlayer(t);
	}

	private static bool IsEagleEyeFinisher(IBattleChara t)
	{
		return t.MaxHp > 0 && MchPvPWildfire.IsAttackable(t) && IsEagleEyePlayerAllowed(t)
			&& t.GetHealthRatio() <= Service.Config.PvPKillPriorityThreshold;
	}

	private bool TryUseEagleEyeShot(IAction? nextGCD, out IAction? action)
	{
		action = null;
		if (!Service.Config.MchPvPSmartEagleEyeShot)
		{
			if (DataCenter.IsPvP && Service.Config.MchPvPEagleEyePlayersOnly)
			{
				return EagleEyeShotPvP.CanUse(out action, targetFilter: IsEagleEyePlayerAllowed);
			}

			return EagleEyeShotPvP.CanUse(out action);
		}

		var wildfire = MchPvPWildfire.FindActiveTarget();
		if (wildfire != null && MchPvPWildfire.RangeDistance(wildfire) <= EagleEyeShotPvP.Info.Range
			&& MchPvPWildfire.TryGet(wildfire, out var hits, out var remaining)
			&& hits < MchPvPWildfire.HitsToDetonate)
		{
			var id = wildfire.GameObjectId;
			var guarded = MchPvPWildfire.IsGuarded(wildfire);
			var finisher = IsEagleEyeFinisher(wildfire);
			var locked = Service.Config.MchPvPStickToWildfire;

			// Prefer the usual Wildfire -> Full Metal Field opener (two hits) before spending Eagle Eye Shot.
			var waitForFullMetal = hits == 0 && !guarded && !finisher && remaining > 5f
				&& nextGCD != null && nextGCD.IsTheSameTo(false, ActionID.FullMetalFieldPvP);

			if (!locked)
			{
				if (TryFinishWithEagleEyeShot(out action, true))
				{
					return true;
				}
			}

			// Eagle Eye Shot adds one hit to our Wildfire and ignores Guard.
			if (!waitForFullMetal && remaining > 0.5f
				&& EagleEyeShotPvP.CanUse(out action, targetOverride: TargetType.LowHPPercent,
					targetFilter: t => t.GameObjectId == id && MchPvPWildfire.IsAttackable(t) && IsEagleEyePlayerAllowed(t)))
			{
				return true;
			}

			if (locked)
			{
				action = null;
				return false;
			}
		}
		else if (Service.Config.MchPvPStickToWildfire && wildfire != null
			&& MchPvPWildfire.RangeDistance(wildfire) <= EagleEyeShotPvP.Info.Range)
		{
			// Wildfire was just used and its status has not appeared yet.
			return false;
		}

		return TryFinishWithEagleEyeShot(out action, false);
	}

	private bool TryFinishWithEagleEyeShot(out IAction? action, bool guardedOnly)
	{
		if (EagleEyeShotPvP.CanUse(out action, targetOverride: TargetType.LowHPPercent,
			targetFilter: t => IsEagleEyeFinisher(t) && MchPvPWildfire.IsGuarded(t)))
		{
			return true;
		}

		if (!guardedOnly && EagleEyeShotPvP.CanUse(out action, targetOverride: TargetType.LowHPPercent,
			targetFilter: IsEagleEyeFinisher))
		{
			return true;
		}

		action = null;
		return false;
	}

	protected override bool AttackAbility(IAction nextGCD, out IAction? action)
	{
		if (TryUsePvPLimitBreak(isGcdPass: false, out action))
		{
			return true;
		}

		if (nextGCD.IsTheSameTo(false, ActionID.DrillPvP, ActionID.BioblasterPvP, ActionID.AirAnchorPvP, ActionID.ChainSawPvP))
		{
			if (AnalysisPvP.CanUse(out action, usedUp: true))
			{
				return true;
			}
		}

		if (Service.Config.MchPvPWildfireLowestTarget)
		{
			if (StatusHelper.PlayerHasStatus(true, StatusID.Overheated_3149)
				&& MchPvPWildfire.FindActiveTarget() == null
				&& WildfirePvP.CanUse(out action, targetOverride: TargetType.LowHPPercent, targetFilter: IsVulnerable))
			{
				return true;
			}
		}
		else if (WildfirePvP.CanUse(out action))
		{
			if (StatusHelper.PlayerHasStatus(true, StatusID.Overheated_3149))
			{
				return true;
			}
		}

		if (Service.Config.MchPvPSmartEagleEyeShot && TryUseEagleEyeShot(nextGCD, out action))
		{
			return true;
		}

		if (BishopAutoturretPvP.CanUse(out action))
		{
			return true;
		}

		if (!Service.Config.MchPvPSmartEagleEyeShot)
		{
			var eagleEyeReady = DataCenter.IsPvP && Service.Config.MchPvPEagleEyePlayersOnly
				? EagleEyeShotPvP.CanUse(out action, targetFilter: IsEagleEyePlayerAllowed)
				: EagleEyeShotPvP.CanUse(out action);
			if (eagleEyeReady)
			{
				return true;
			}
		}

		return base.AttackAbility(nextGCD, out action);
	}

	#endregion

	#region GCDs
	private bool TrySecureKillWithInstant(out IAction? action)
	{
		action = null;

		if (StatusHelper.PlayerHasStatus(true, StatusID.Overheated_3149)
			&& !StatusHelper.PlayerHasStatus(true, StatusID.Analysis)
			&& BlazingShotPvP.Info.CastTime <= 0f
			&& BlazingShotPvP.CanUse(out action))
		{
			return true;
		}

		if (DrillPvP.Info.CastTime <= 0f && DrillPvP.CanUse(out action, usedUp: true))
		{
			return true;
		}

		if (BioblasterPvP.Info.CastTime <= 0f && BioblasterPvP.CanUse(out action, usedUp: true))
		{
			return true;
		}

		if (AirAnchorPvP.Info.CastTime <= 0f && AirAnchorPvP.CanUse(out action, usedUp: true))
		{
			return true;
		}

		if (ChainSawPvP.Info.CastTime <= 0f && ChainSawPvP.CanUse(out action, usedUp: true))
		{
			return true;
		}

		if (!StatusHelper.PlayerHasStatus(true, StatusID.Overheated_3149)
			&& ScattergunPvP.Info.CastTime <= 0f
			&& ScattergunPvP.CanUse(out action))
		{
			return true;
		}

		if (FullMetalFieldPvP.Info.CastTime <= 0f && FullMetalFieldPvP.CanUse(out action))
		{
			return true;
		}

		if (EagleEyeShotPvP.Info.CastTime <= 0f
			&& EagleEyeShotPvP.CanUse(out action, targetOverride: TargetType.LowHPPercent,
				targetFilter: t => IsEagleEyePlayerAllowed(t) && PvPKillSecure.IsLowEnemyPlayer(t)))
		{
			return true;
		}

		action = null;
		return false;
	}

	protected override bool GeneralGCD(out IAction? action)
	{
		if (TryUsePvPLimitBreak(isGcdPass: true, out action))
		{
			return true;
		}

		if (FullMetalFieldPvP.CanUse(out action))
		{
			return true;
		}

		if (BlazingShotPvP.CanUse(out action))
		{
			if (StatusHelper.PlayerHasStatus(true, StatusID.Overheated_3149) && !StatusHelper.PlayerHasStatus(true, StatusID.Analysis))
			{
				return true;
			}
		}

		if (DrillPvP.CanUse(out action, usedUp: true))
		{
			return true;
		}

		if (BioblasterPvP.CanUse(out action, usedUp: true))
		{
			return true;
		}

		if (AirAnchorPvP.CanUse(out action, usedUp: true))
		{
			return true;
		}

		if (ChainSawPvP.CanUse(out action, usedUp: true))
		{
			return true;
		}

		if (ScattergunPvP.CanUse(out action))
		{
			if (!StatusHelper.PlayerHasStatus(true, StatusID.Overheated_3149))
			{
				return true;
			}
		}

		if (PvPKillSecure.IsActive() && TrySecureKillWithInstant(out action))
		{
			return true;
		}

		if (BlastChargePvP.CanUse(out action))
		{
			return true;
		}

		return base.GeneralGCD(out action);
	}
	#endregion
}