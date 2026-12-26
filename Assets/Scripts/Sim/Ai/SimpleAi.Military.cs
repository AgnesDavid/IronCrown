using System;
using System.Collections.Generic;

namespace IronCrown.Sim
{
    public sealed partial class SimpleAi
    {
	private void Military(World w, Situation s)
	{
		if (w.InPeace)
		{
			_pushing = false;
			_waitingToPush = 0f;
			GatherIdle(w, s);
			return;
		}
		if (!HoldAttacks)
		{
			Harass(w, s);
		}
		if (_pushing && !_allIn && s.MyStrength < _pushStrengthAtStart * 0.5f)
		{
			_pushing = false;
			_pushCooldown = 20f;
			MoveArmy(w, s.RallyX, s.RallyZ);
			return;
		}
		int num = MinArmyToPush;
		if (_intel.Total > 0 && _intel.IsFresh(w.Time, 60f))
		{
			if (_intel.Total <= 2)
			{
				num = Math.Min(num, 5);
			}
			else if (_intel.Total >= 12)
			{
				num = Math.Min(40, num + 2);
			}
		}
		if (s.AliveMilitary < num)
		{
			_waitingToPush = 0f;
			GatherIdle(w, s);
			return;
		}
		if (HoldAttacks && !_pushing)
		{
			_waitingToPush = 0f;
			GatherIdle(w, s);
			return;
		}
		_waitingToPush += ThinkStep();
		float num2 = PushAdvantage;
		_allIn = false;
		if (_waitingToPush > 180f)
		{
			num2 = 0.75f;
			_allIn = true;
		}
		else if (_waitingToPush > 120f)
		{
			num2 = Math.Min(num2, 0.95f);
		}
		else if (_waitingToPush > 60f)
		{
			num2 = Math.Min(num2, 1.05f);
		}
		float num3 = s.MyStrength / Math.Max(1f, s.EnemyArmyStrength);
		if (!_pushing && num3 >= num2 && _pushCooldown <= 0f)
		{
			Building building = NearestFoeCastle(w);
			if (building != null)
			{
				_pushing = true;
				PushCount++;
				if (FirstPushAt < 0f)
				{
					FirstPushAt = w.Time;
				}
				_waitingToPush = 0f;
				_pushElapsed = 0f;
				_pushStrengthAtStart = s.MyStrength;
				_pushCooldown = 20f;
				List<int> list = new List<int>();
				for (int i = 0; i < w.Units.Count; i++)
				{
					Unit unit = w.Units[i];
					if (unit.Alive && unit.Team == Team && unit.IsMilitary && !IsScout(unit)
						&& !IsRetreating(unit))
					{
						list.Add(unit.Id);
					}
				}
				Building building2 = PickAttackTarget(w, s);
				_raidTargetId = building2?.Id ?? (-1);
				float x = building2?.X ?? building.X;
				float z = building2?.Z ?? building.Z;
				if (list.Count > 0)
				{
					w.CommandAttackMove(list, x, z);
				}
				return;
			}
		}
		if (_pushing)
		{
			if (!_allIn)
			{
				PullWoundedHome(w, s);
			}
			if (FocusFire)
			{
				FocusFireTick(w);
			}
			// 2026-12-24：增援必须跟着主攻目标走。之前这里固定用 NearestFoeCastle，
			// 多敌侧时主攻打右、增援却去左，整个方向就散成两路。
			Building building3 = _raidTargetId >= 0 ? w.GetEntity(_raidTargetId) as Building : null;
			if (building3 == null || !building3.Alive) building3 = NearestFoeCastle(w);
			if (building3 != null && !_allIn)
			{
				ReinforceFront(w, building3.X, building3.Z);
			}
			_pushElapsed += ThinkStep();
			if (_pushElapsed > 25f)
			{
				_pushElapsed = 0f;
				Building building4 = PickAttackTarget(w, s);
				if (building4 != null)
				{
					_raidTargetId = building4.Id;
					AttackMoveArmy(w, building4.X, building4.Z);
				}
			}
		}
		else
		{
			GatherIdle(w, s);
		}
	}
    }
}
