using UnityEngine;using UnityEngine.AI;public partial class BotMover {
[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
#if SPT5
	public bool FindBetterPosition(Vector3 castPoint, out Vector3 betterPosition)
    {
        betterPosition = LegacyFallback(castPoint);
        return true;
    }

    private Vector3 LegacyFallback(Vector3 castPoint)
#else
    public Vector3 FindBetterPosition(Vector3 castPoint)
#endif
	{
		if (_prevSuccessLinkedFrom.sqrMagnitude > 0.1f)
		{
			Vector3 normalized = (_owner.Mover.ActualPathController.CurrentCornerPoint - _owner.Mover.ActualPathController.PrevCorner).normalized;
			if (NavMesh.SamplePosition(_prevSuccessLinkedFrom + normalized, out var _, 100f, -1))
			{
				return _prevSuccessLinkedFrom + normalized;
			}
			if (NavMesh.SamplePosition(_prevSuccessLinkedFrom + normalized * 2f, out var _, 100f, -1))
			{
				return _prevSuccessLinkedFrom + normalized * 2f;
			}
			if (NavMesh.SamplePosition(castPoint, out var hit3, 100f, -1))
			{
				return hit3.position;
			}
			if (NavMesh.SamplePosition(castPoint + Vector3.up * 50f, out var hit4, 100f, -1))
			{
				return hit4.position;
			}
		}
		else
		{
			if (NavMesh.SamplePosition(castPoint, out var hit5, 100f, -1))
			{
				return hit5.position;
			}
			if (NavMesh.SamplePosition(castPoint + Vector3.up * 50f, out var hit6, 100f, -1))
			{
				return hit6.position;
			}
		}
		return PositionOnWayInner;
	}

}
