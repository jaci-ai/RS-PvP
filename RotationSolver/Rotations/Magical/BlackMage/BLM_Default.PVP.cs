namespace RotationSolver.Rotations.Magical.BlackMage;

[Rotation("Default PVP", CombatType.PvP, GameVersion = "7.58", RotationType = RotationType.Reborn)]
[SourceCode(Path = "main/Rotations/Magical/BlackMage/BLM_Default.PVP.cs")]

public class BLM_DefaultPVP : BlackMageRotation
{
	#region Configurations
	[Range(0, 1, ConfigUnitType.Percent)]
	[RotationConfig(CombatType.PvP, Name = "Upper HP threshold you need to be to use Xenoglossy as a damage oGCD")]
	public float XenoglossyHighHP { get; set; } = 0.8f;

	[Range(0, 1, ConfigUnitType.Percent)]
	[RotationConfig(CombatType.PvP, Name = "Lower HP threshold you need to be to use Xenoglossy as a heal oGCD")]
	public float XenoglossyLowHP { get; set; } = 0.5f;
	#endregion

	#region oGCDs
	[RotationDesc(ActionID.WreathOfIcePvP)]
	protected override bool DefenseSingleAbility(IAction nextGCD, out IAction? action)
	{
		if (WreathOfIcePvP.CanUse(out action))
		{
			return true;
		}

		return base.DefenseSingleAbility(nextGCD, out action);
	}

	private static bool IsKillTarget(IBattleChara t)
	{
		return PvPPressure.IsAlive(t)
			&& (!PvPKillSecure.LimitBreakPlayersOnly || PvPKillSecure.IsEnemyPlayer(t))
			&& t.GetHealthRatio() <= Service.Config.PvPKillPriorityThreshold
			&& !t.HasStatus(false, StatusID.Guard)
			&& !t.HasInvincibleStatus();
	}

	private static int CountEnemyPlayersInRange(float range)
	{
		var count = 0;
		foreach (var hostile in AllHostileTargets)
		{
			if (hostile is Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter && PvPPressure.IsAlive(hostile) && hostile.DistanceToPlayer() <= range)
			{
				count++;
			}
		}

		return count;
	}

	private static bool HasKillTargetInRange(float range)
	{
		foreach (var hostile in AllHostileTargets)
		{
			if (hostile != null && hostile.DistanceToPlayer() <= range && IsKillTarget(hostile))
			{
				return true;
			}
		}

		return false;
	}

	private bool TryUsePvPLimitBreak(bool isGcdPass, out IAction? action)
	{
		action = null;
		if (!Service.Config.AutoUsePvPLimitBreak || LimitBreakPvP == null || HasPvPSoulResonance || LimitBreakPvP.Info.IsRealGCD != isGcdPass)
		{
			return false;
		}

		var nearby = PvPKillSecure.LimitBreakPlayersOnly ? CountEnemyPlayersInRange(25f) : NumberOfHostilesInRangeOf(25);
		if (nearby < 2 && !HasKillTargetInRange(25f))
		{
			return false;
		}

		return LimitBreakPvP.CanUse(out action, usedUp: true);
	}

	protected override bool AttackAbility(IAction nextGCD, out IAction? action)
	{
		if (TryUsePvPLimitBreak(isGcdPass: false, out action))
		{
			return true;
		}

		if (PhantomDartPvP.CanUse(out action, targetOverride: TargetType.LowHPPercent, targetFilter: IsKillTarget))
		{
			return true;
		}

		if (RustPvP.CanUse(out action))
		{
			return true;
		}

		if (PhantomDartPvP.CanUse(out action))
		{
			return true;
		}

		if (LethargyPvP.CanUse(out action))
		{
			return true;
		}

		return base.AttackAbility(nextGCD, out action);
	}

	protected override bool GeneralAbility(IAction nextGCD, out IAction? action)
	{
		if (WreathOfFirePvP.CanUse(out action) && InCombat)
		{
			return true;
		}

		return base.GeneralAbility(nextGCD, out action);
	}

	#endregion

	#region GCDs
	private bool TrySecureKillWithInstant(out IAction? action)
	{
		action = null;

		if (PhantomDartPvP.Info.CastTime <= 0f
			&& PhantomDartPvP.CanUse(out action, targetOverride: TargetType.LowHPPercent, targetFilter: IsKillTarget))
		{
			return true;
		}

		if (XenoglossyPvP.Info.CastTime <= 0f
			&& XenoglossyPvP.CanUse(out action, usedUp: true, targetOverride: TargetType.LowHPPercent, targetFilter: IsKillTarget))
		{
			return true;
		}

		if (ParadoxPvP.Info.CastTime <= 0f
			&& ParadoxPvP.CanUse(out action, targetOverride: TargetType.LowHPPercent, targetFilter: IsKillTarget))
		{
			return true;
		}

		if (FrostStarPvP.Info.CastTime <= 0f && FrostStarPvP.CanUse(out action))
		{
			return true;
		}

		if (FreezePvP.Info.CastTime <= 0f && FreezePvP.CanUse(out action))
		{
			return true;
		}

		if (BurstPvP.Info.CastTime <= 0f && NumberOfHostilesInRangeOf(6) > 0 && BurstPvP.CanUse(out action))
		{
			return true;
		}

		if (HighBlizzardIiPvP.Info.CastTime <= 0f && HighBlizzardIiPvP.CanUse(out action))
		{
			return true;
		}

		if (BlizzardIvPvP.Info.CastTime <= 0f && BlizzardIvPvP.CanUse(out action))
		{
			return true;
		}

		if (BlizzardIiiPvP.Info.CastTime <= 0f && BlizzardIiiPvP.CanUse(out action))
		{
			return true;
		}

		if (BlizzardPvP.Info.CastTime <= 0f && BlizzardPvP.CanUse(out action))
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

		if (XenoglossyPvP.CanUse(out action, usedUp: true, targetOverride: TargetType.LowHPPercent, targetFilter: IsKillTarget))
		{
			return true;
		}

		if (ParadoxPvP.Info.CastTime <= 0f && ParadoxPvP.CanUse(out action, targetOverride: TargetType.LowHPPercent, targetFilter: IsKillTarget))
		{
			return true;
		}

		if (PvPKillSecure.IsActive() && TrySecureKillWithInstant(out action))
		{
			return true;
		}

		if (CometPvP.CanUse(out action))
		{
			return true;
		}

		if (FlareStarPvP.CanUse(out action))
		{
			return true;
		}

		if (FrostStarPvP.CanUse(out action))
		{
			return true;
		}

		if (FlarePvP.CanUse(out action))
		{
			return true;
		}

		if (FreezePvP.CanUse(out action))
		{
			return true;
		}

		if (XenoglossyPvP.CanUse(out action, usedUp: true)
			&& (Player?.GetHealthRatio() < XenoglossyLowHP || Player?.GetHealthRatio() > XenoglossyHighHP))
		{
			return true;
		}

		if (ParadoxPvP.CanUse(out action))
		{
			return true;
		}

		if (NumberOfHostilesInRangeOf(6) > 0 && BurstPvP.CanUse(out action))
		{
			return true;
		}

		if (HighFireIiPvP.CanUse(out action, skipAoeCheck: true))
		{
			return true;
		}

		if (HighBlizzardIiPvP.CanUse(out action))
		{
			return true;
		}

		if (IsMoving && BlizzardIvPvP.CanUse(out action))
		{
			return true;
		}

		if (IsMoving && BlizzardIiiPvP.CanUse(out action))
		{
			return true;
		}

		if (BlizzardPvP.CanUse(out action))
		{
			return true;
		}

		if (FirePvP.CanUse(out action))
		{
			return true;
		}
		return base.GeneralGCD(out action);
	}
	#endregion
}