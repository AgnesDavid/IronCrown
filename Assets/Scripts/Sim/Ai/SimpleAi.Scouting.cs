using System;
using System.Collections.Generic;

namespace IronCrown.Sim
{
    public sealed partial class SimpleAi
    {
	private void UpdateScouting(World w, Situation s)
	{
		if (_scoutUnitId >= 0)
		{
			if (!(w.GetEntity(_scoutUnitId) is Unit { Alive: not false } unit))
			{
				_scoutUnitId = -1;
				_scoutLost = true;
			}
			else
			{
				_intel.Observe(w, PrimaryFoe(w), unit.X, unit.Z, 18f, w.Time, unit.Id);
				bool flag = false;
				for (int i = 0; i < w.Units.Count; i++)
				{
					Unit unit2 = w.Units[i];
					if (unit2.Alive && w.IsFoe(Team, unit2.Team) && unit2.TargetId == unit.Id)
					{
						flag = true;
						break;
					}
				}
				Building building = w.NearestCastle(Team, 0f, 0f);
				bool flag2 = building != null && unit.DistTo(building.X, building.Z) > 60f && _intel.HasBase && Math.Abs(unit.X - _intel.LastBaseX) < 18f && Math.Abs(unit.Z - _intel.LastBaseZ) < 18f;
				if (building != null && (flag || flag2))
				{
					w.CommandMove(new List<int>(1) { unit.Id }, building.X, building.Z);
					_scoutUnitId = -1;
					_scoutLost = false;
				}
				if (!flag && _intel.HasBase && building != null && !(building != null && flag2) && unit.DistTo(building.X, building.Z) > 30f)
				{
					ResNode resNode = null;
					float num = float.MaxValue;
					for (int j = 0; j < w.Nodes.Count; j++)
					{
						ResNode resNode2 = w.Nodes[j];
						if (resNode2.Alive && !(resNode2.Amount <= 200f) && !(resNode2.DistTo(unit) > 22f))
						{
							float num2 = resNode2.DistTo(unit);
							if (num2 < num)
							{
								num = num2;
								resNode = resNode2;
							}
						}
					}
					if (resNode != null)
					{
						_intel.LastEnemyNodeX = resNode.X;
					}
					if (resNode != null)
					{
						_intel.LastEnemyNodeZ = resNode.Z;
					}
					if (resNode != null)
					{
						_intel.LastEnemyNodeKind = resNode.Kind;
					}
					if (resNode != null)
					{
						_intel.HasEnemyNode = true;
					}
					if (resNode != null)
					{
						_intel.LastEnemyNodeTime = w.Time;
					}
				}
			}
		}
		_scoutTimer -= ThinkStep();
		if (_scoutTimer > 0f)
		{
			return;
		}
		if (s.TotalMilitary < 2)
		{
			_scoutTimer = 10f;
			return;
		}
		// 2026-12-22 C：长期没有情报时，优先派最快的兵（骑兵）主动侦察，
		// 不等到正常周期或只等步兵。
		if (w.Time - _intel.LastSeenTime > 150f)
		{
			_scoutTimer = 10f;
			if (_scoutUnitId < 0)
			{
				Unit fast = null;
				for (int i = 0; i < w.Units.Count; i++)
				{
					Unit u = w.Units[i];
					if (!u.Alive || u.Team != Team || !u.IsMilitary) continue;
					if (fast == null || u.Def.Speed > fast.Def.Speed) fast = u;
				}
				if (fast != null)
				{
					Building enemyBase = NearestFoeCastle(w);
					float sx = enemyBase != null ? enemyBase.X : (_intel.HasBase ? _intel.LastBaseX : 0f);
					float sz = enemyBase != null ? enemyBase.Z : (_intel.HasBase ? _intel.LastBaseZ : 0f);
					w.CommandMove(new List<int>(1) { fast.Id }, sx + 10f, sz + 10f);
					_scoutUnitId = fast.Id;
					ScoutDispatches++;
				}
			}
			return;
		}
		if (_scoutUnitId >= 0)
		{
			_scoutTimer = 10f;
			return;
		}
		Building building2 = NearestFoeCastle(w);
		float num3 = building2?.X ?? 0f;
		float num4 = building2?.Z ?? 0f;
		bool flag3 = building2 != null;
		if (!flag3 && _intel.HasBase)
		{
			num3 = _intel.LastBaseX;
			num4 = _intel.LastBaseZ;
			flag3 = true;
		}
		Unit unit3 = (flag3 ? PickScout(w) : null);
		if (unit3 == null)
		{
			_scoutTimer = 10f;
			return;
		}
		float num5 = Math.Max(20f, ScoutInterval);
		if (w.Time - _intel.LastSeenTime > 150f)
		{
			num5 *= 0.6f;
		}
		_scoutTimer = Math.Max(20f, num5);
		_scoutUnitId = unit3.Id;
		_scoutLost = false;
		ScoutDispatches++;
		w.CommandMove(new List<int>(1) { unit3.Id }, num3 + 10f, num4 + 10f);
	}

	private Unit PickScout(World w)
	{
		Unit unit = null;
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit2 = w.Units[i];
			if (unit2.Alive && unit2.Team == Team && unit2.IsMilitary)
			{
				if (unit2.Type == UnitType.Cavalry)
				{
					return unit2;
				}
				if (unit == null && unit2.Type == UnitType.Soldier)
				{
					unit = unit2;
				}
			}
		}
		return unit;
	}
    }
}
