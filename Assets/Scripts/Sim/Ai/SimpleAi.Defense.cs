using System;
using System.Collections.Generic;

namespace IronCrown.Sim
{
    public sealed partial class SimpleAi
    {
	private bool Defend(World w, Situation s)
	{
		if (s.HomeIntruders == 0)
		{
			// 2026-12-23 G：2v2/3v3 队友基地被入侵时，派附近一部分守军支援，不把主攻全拉走。
			if (s.HasAllyHome && s.AllyHomeIntruders > 0 && s.NearestAllyIntruder != null
				&& s.AllyHomeIntruders < s.HomeStrength * 0.8f
				&& s.AllyHomeIntruders < s.AllyHomeStrength * 0.65f)
			{
				_defendReissue -= ThinkStep();
				if (_defendReissue <= 0f)
				{
					_defendReissue = 5f;
					_defendOrdered.Clear();
				}
				_defendIds.Clear();
				Building ownHome = w.NearestCastle(Team, 0f, 0f);
				for (int ai = 0; ai < w.Units.Count; ai++)
				{
					Unit au = w.Units[ai];
					if (!au.Alive || au.Team != Team || !au.IsMilitary || IsScout(au)
						|| au.DistTo(ownHome) > 25f || IsHomeGuard(w, au) || _defendOrdered.Contains(au.Id))
						continue;
					// 2v2/3v3：被队友基地入侵时，优先调远程兵支援（一般不会被近战秒掉），弓兵不足再拉近战。
					if (s.AllyDistance >= 45f && au.Def.Range <= 2f && _defendIds.Count < 4) continue;
					_defendIds.Add(au.Id);
					// 入侵规模越大、己方驻地军越多，派出的支援越多；最少 3、最多 30。
					if (ai == 0)
					{
						int cap = Math.Clamp((int)(s.HomeStrength / 80f), 3, 30);
						if (s.AllyDistance < 45f) cap = Math.Min(60, cap * 2);
						_allySupportCap = cap;
					}
					if (_defendIds.Count >= _allySupportCap) break;
				}
				if (_defendIds.Count > 0)
				{
					w.CommandMove(_defendIds, s.AllyHomeX, s.AllyHomeZ);
					for (int ai = 0; ai < _defendIds.Count; ai++) _defendOrdered.Add(_defendIds[ai]);
				}
			}
			if (_defendMode != 0)
			{
				_pushCooldown = Math.Max(_pushCooldown, 5f);
			}
			if (_farmersHiding.Count > 0)
			{
				for (int i = 0; i < _farmersHiding.Count; i++)
				{
					if (w.GetEntity(_farmersHiding[i]) is Unit { Alive: not false } unit && unit.Team == Team && unit.Type == UnitType.Peasant && unit.State == UnitState.Idle)
					{
						ResType kind = PickResource(w, w.Players[(int)Team], 0, 0, 0);
						ResNode resNode = PickNodeFor(w, kind, unit.X, unit.Z);
						if (resNode != null)
						{
							w.CommandGather(new List<int>(1) { unit.Id }, resNode.Id);
						}
					}
				}
				_farmersHiding.Clear();
			}
			_defendTargetId = -1;
			_defendMode = 0;
			_defendOrdered.Clear();
			return false;
		}
		Entity nearestIntruder = s.NearestIntruder;
		if (nearestIntruder == null)
		{
			return false;
		}
		float num = s.HomeStrength;
		if (TowerCovering(Team, nearestIntruder.X, nearestIntruder.Z, w))
		{
			num += 55f;
		}
		float num2 = nearestIntruder.DistTo(s.Castle.X, s.Castle.Z);
		float num3 = Math.Max(1f, DefenseRadius);
		if (num2 > num3 * 0.75f)
		{
			num *= Math.Max(0.75f, 1f - (num2 - num3 * 0.75f) / (num3 * 0.5f) * 0.25f);
		}
		else if (num2 <= num3 * 0.4f)
		{
			num *= 1.1f;
		}
		float num4 = num / Math.Max(1f, s.IntruderStrength);
		_defendHold -= ThinkStep();
		int num5 = _defendMode;
		if (num5 == 0)
		{
			num5 = ((num4 < 0.9f) ? 1 : 2);
		}
		else if (_defendHold <= 0f)
		{
			if (num4 >= 1.35f)
			{
				num5 = 2;
			}
			else if (num4 < 0.9f)
			{
				num5 = 1;
			}
		}
		if (num5 != _defendMode)
		{
			_defendMode = num5;
			_defendHold = 3f;
			_defendOrdered.Clear();
		}
		if (_defendMode == 2 && nearestIntruder.Id != _defendTargetId)
		{
			_defendTargetId = nearestIntruder.Id;
			_defendOrdered.Clear();
		}
		_defendTargetId = nearestIntruder.Id;
		bool flag = _defendMode == 2;
		_defendReissue -= ThinkStep();
		if (_defendReissue <= 0f)
		{
			_defendReissue = 3f;
			_defendOrdered.Clear();
		}
		// 2026-12-22 D：主攻进行中回防只拉回主城附近的部队，外围主力继续压制。
		float num6 = (flag ? (DefenseRadius * 1.2f) : (_pushing ? Math.Min(DefenseRadius, 24f) : float.MaxValue));
		_defendIds.Clear();
		for (int j = 0; j < w.Units.Count; j++)
		{
			Unit unit2 = w.Units[j];
			if (unit2.Alive && unit2.Team == Team && unit2.IsMilitary && !IsScout(unit2) && !_defendOrdered.Contains(unit2.Id) && (!(num6 < float.MaxValue) || !(unit2.DistTo(s.Castle.X, s.Castle.Z) > num6)))
			{
				_defendIds.Add(unit2.Id);
			}
		}
		if (_defendIds.Count > 0)
		{
			if (flag)
			{
				w.CommandAttack(_defendIds, nearestIntruder.Id);
			}
			else
			{
				w.CommandMove(_defendIds, s.Castle.X, s.Castle.Z);
			}
			for (int k = 0; k < _defendIds.Count; k++)
			{
				_defendOrdered.Add(_defendIds[k]);
			}
		}
		if (!flag && s.HomeIntruders > 0)
		{
			_hidingNow.Clear();
			for (int l = 0; l < w.Units.Count; l++)
			{
				Unit unit3 = w.Units[l];
				if (unit3.Alive && unit3.Team == Team && unit3.Type == UnitType.Peasant && unit3.State != UnitState.Building && !(unit3.DistTo(s.Castle.X, s.Castle.Z) > DefenseRadius * 0.75f) && unit3.State != 0 && !(unit3.DistTo(s.Castle.X, s.Castle.Z) < 4f) && !_farmersHiding.Contains(unit3.Id))
				{
					_farmersHiding.Add(unit3.Id);
					_hidingNow.Add(unit3.Id);
				}
			}
			if (_hidingNow.Count > 0)
			{
				int gx = 0;
				int gy = 0;
				float wx = s.Castle.X;
				float wz = s.Castle.Z;
				if (w.Map.NearestPassable(s.Castle.X, s.Castle.Z, out gx, out gy))
				{
					w.Map.CellToWorld(gx, gy, out wx, out wz);
				}
				w.CommandMove(_hidingNow, wx, wz);
			}
		}
		else if (_farmersHiding.Count > 0)
		{
			for (int m = 0; m < _farmersHiding.Count; m++)
			{
				if (w.GetEntity(_farmersHiding[m]) is Unit { Alive: not false } unit4 && unit4.Team == Team && unit4.Type == UnitType.Peasant && unit4.State == UnitState.Idle)
				{
					ResType kind2 = PickResource(w, w.Players[(int)Team], 0, 0, 0);
					ResNode resNode2 = PickNodeFor(w, kind2, unit4.X, unit4.Z);
					if (resNode2 != null)
					{
						w.CommandGather(new List<int>(1) { unit4.Id }, resNode2.Id);
					}
				}
			}
			_farmersHiding.Clear();
		}
		_pushing = false;
		if (_defendMode == 1)
		{
			_pushCooldown = Math.Max(_pushCooldown, 10f);
		}
		return true;
	}
    }
}
