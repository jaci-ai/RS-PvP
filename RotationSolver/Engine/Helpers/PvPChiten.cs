using ECommons.GameFunctions;

namespace RotationSolver.Engine.Helpers;

internal static class PvPChiten
{
	// Hissatsu: Chiten on the Samurai. Hitting them while this is up applies Kuzushi.
	internal const ushort ChitenStatusId = 1240;

	internal static bool ShouldAvoid(IBattleChara? target)
	{
		return DataCenter.IsPvP && Service.Config.PvpDontAttackSamuraiUnderChiten && HasChiten(target);
	}

	// Scan every status slot, not just the first NumValidStatuses entries.
	internal static unsafe bool HasChiten(IBattleChara? battleChara)
	{
		if (battleChara == null)
		{
			return false;
		}

		var chara = battleChara.Struct();
		if (chara == null)
		{
			return false;
		}

		var statuses = chara->StatusManager.Status;
		for (var i = 0; i < statuses.Length; i++)
		{
			if (statuses[i].StatusId == ChitenStatusId)
			{
				return true;
			}
		}

		return false;
	}
}
