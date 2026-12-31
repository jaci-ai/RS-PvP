using Dalamud.Game.ClientState.Objects.SubKinds;
using ECommons.DalamudServices;
using ECommons.GameHelpers;

namespace RotationSolver.Engine.Helpers;

internal static class PvPKillSecure
{
	internal static bool IsEnemyPlayer(IBattleChara? target)
	{
		return target is IPlayerCharacter;
	}

	internal static bool IsEnemyTank(IBattleChara? target)
	{
		return target is IPlayerCharacter && target.IsJobCategory(JobRole.Tank);
	}

	internal static bool IsTankKillable(IBattleChara? target)
	{
		return target != null && target.MaxHp > 0 && target.CurrentHp > 0 && !target.IsDead
			&& PvPPressure.RawRatio(target) <= Service.Config.PvPKillPriorityThreshold;
	}

	internal static bool IsTankLimitBreakKillable(IBattleChara? target)
	{
		return IsTankKillable(target) && target!.CurrentHp <= 32000;
	}

	internal static bool LimitBreakPlayersOnly =>
		DataCenter.IsPvP && Service.Config.PvpLimitBreakPlayersOnly;

	internal static bool IsLowEnemyPlayer(IBattleChara? target)
	{
		return target != null
			&& target is IPlayerCharacter
			&& target.MaxHp > 0
			&& target.CurrentHp > 0
			&& !target.IsDead
			&& target.GetHealthRatio() <= Service.Config.PvPKillPriorityThreshold;
	}

	// True when the current target, or the best nearby enemy player, is low enough to secure.
	internal static bool IsActive()
	{
		if (!DataCenter.IsPvP || !Service.Config.PvpPreferInstantsToSecureKills || Player.Object == null)
		{
			return false;
		}

		if (Svc.Targets.Target is IBattleChara current && IsLowEnemyPlayer(current))
		{
			return true;
		}

		var hostiles = DataCenter.AllHostileTargets;
		if (hostiles == null)
		{
			return false;
		}

		foreach (var hostile in hostiles)
		{
			if (IsLowEnemyPlayer(hostile) && hostile.DistanceToPlayer() <= 25f)
			{
				return true;
			}
		}

		return false;
	}
}
