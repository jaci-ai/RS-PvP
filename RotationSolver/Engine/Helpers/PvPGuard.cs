using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace RotationSolver.Engine.Helpers;

internal static class PvPGuard
{
	private static long _holdUntil;
	private static long _autoUsedUntil;
	private static long _firstFail;
	private static long _backoffUntil;
	private static long _lastCancel;

	internal static void OnAutoFail()
	{
		var now = Environment.TickCount64;
		if (_firstFail == 0 || now - _firstFail > 3000)
		{
			_firstFail = now;
		}
		else if (now - _firstFail > 700)
		{
			// Don't let a Guard the game keeps refusing block the rest of the rotation.
			_firstFail = 0;
			_backoffUntil = now + 1500;
		}
	}

	internal static unsafe bool TryBeginCastCancel()
	{
		var now = Environment.TickCount64;
		var am = ActionManager.Instance();
		if (now - _lastCancel < 1500 || am == null || Array.IndexOf(ConfigurationHelper.BadStatus, (ActionStatus)am->GetActionStatus(ActionType.Action, (uint)ActionID.GuardPvP)) >= 0)
		{
			return false;
		}
		_lastCancel = now;
		return true;
	}

	internal static bool IsGuard(uint id)
	{
		return id == (uint)ActionID.GuardPvP || id == (uint)ActionID.GuardPvP_29735;
	}

	// A manual Guard press went to the game: keep RSR from replacing it or breaking it.
	internal static void OnManualPress()
	{
		_holdUntil = Environment.TickCount64 + 800;
	}

	internal static void OnAutoUse()
	{
		_autoUsedUntil = Environment.TickCount64 + 1000;
		_firstFail = 0;
	}

	internal static unsafe bool IsQueuedInGame()
	{
		var am = ActionManager.Instance();
		return am != null && am->ActionQueued && IsGuard(am->QueuedActionId);
	}

	internal static bool ShouldHold()
	{
		return DataCenter.IsPvP && (Environment.TickCount64 < _holdUntil || IsQueuedInGame());
	}

	internal static bool IsWanted()
	{
		if (!DataCenter.IsPvP)
		{
			return false;
		}

		var player = Player.Object;
		if (player == null || player.IsDead || player.CurrentHp == 0 || player.MaxHp == 0)
		{
			return false;
		}

		var threshold = Service.Config.HealthForGuard;
		if (threshold <= 0f)
		{
			return false;
		}

		// Raw HP: GetHealthRatio adds healing that has not landed yet.
		var ratio = PvPPressure.RawRatio(player);
		var wanted = ratio <= threshold
			|| (Service.Config.PvpGuardWhenFocused && ratio <= Service.Config.PvpGuardFocusHp
				&& PvPPressure.Attackers(player, player.GameObjectId) >= Service.Config.PvpGuardFocusAttackers);
		if (!wanted)
		{
			return false;
		}

		// 29735 is the version of Guard that cancels an active Guard.
		if (Service.GetAdjustedActionId((uint)ActionID.GuardPvP) != (uint)ActionID.GuardPvP
			|| Environment.TickCount64 < _autoUsedUntil
			|| Environment.TickCount64 < _backoffUntil
			|| CustomRotation.HasPVPGuard)
		{
			return false;
		}

		return !StatusHelper.PlayerHasStatus(true, StatusID.UndeadRedemption) && !StatusHelper.PlayerHasStatus(true, StatusID.InnerRelease_1303);
	}

	internal static bool IsUrgent(IAction? action)
	{
		return action != null && DataCenter.IsPvP && Service.Config.PvpGuardPriority && action.ID == (uint)ActionID.GuardPvP;
	}
}
