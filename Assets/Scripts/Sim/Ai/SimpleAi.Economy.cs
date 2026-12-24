using System;
using System.Collections.Generic;

namespace IronCrown.Sim
{
    public sealed partial class SimpleAi
    {
	private bool Economy(World w, Situation s)
	{
		PlayerState playerState = w.Players[(int)Team];
		if (playerState.Gold < 120 && playerState.Food > 420 && w.SellFood(Team, Math.Min(playerState.Food - 400, 200)))
		{
			return true;
		}
		if (playerState.Wood >= w.CapFor(Team, ResType.Wood) && playerState.Gold < 700 && w.SellWood(Team, 200))
		{
			return true;
		}
		if (playerState.Food >= w.FoodCap(Team) && playerState.Gold < 700 && w.SellFood(Team, 200))
		{
			return true;
		}
		int num = 60;
		if (s.Barracks == 0)
		{
			num = 200;
		}
		else if (TowerTarget >= 2 && s.Towers < TowerTarget)
		{
			num = 140;
		}
		else if (s.Houses < HouseTargetFor(w))
		{
			num = 60;
		}
		else if (s.Barracks < 2 && ArmyTargetFor(w) >= BarracksTwoAtArmy)
		{
			num = 220;
		}
		else if (s.Towers < TowerTarget)
		{
			num = 140;
		}
		int num2 = ((TowerTarget >= 2 && s.Towers < TowerTarget) ? 100 : 0);
		bool flag = TowerTarget > 0 && s.Towers < TowerTarget;
		int num3 = ((playerState.Food < 100 && s.Farms < FarmTargetFor(w) && !flag) ? 60 : num);
		if (playerState.Food < 300 && s.Farms < FarmTargetFor(w) && playerState.Wood >= num3 + 60 + num2 && TryBuild(w, BuildingType.Farm))
		{
			return true;
		}
		int num4 = HouseTargetFor(w);
		if (s.Houses < num4 && playerState.Wood >= num + num2 && TryBuild(w, BuildingType.House))
		{
			return true;
		}
		int num5 = PeasantTargetFor(w);
		if (s.Peasants < 6 && num5 < 6)
		{
			num5 = 6;
		}
		bool flag2 = SavingForUpgrade(w);
		if (!flag2 && s.TotalMilitary >= 8)
		{
			UnitType unitType = PickUpgradeTarget(w);
			if (unitType != 0)
			{
				int level = playerState.UnitLevel[(int)unitType];
				flag2 = playerState.Gold >= Defs.UnitUpgradeGold(level) && playerState.Food >= Defs.UnitUpgradeFood(level);
			}
		}
		if (!flag2 && s.Peasants < num5 && w.CanAfford(Team, UnitType.Peasant) && w.HasPopRoom(Team, UnitType.Peasant) && s.Castle.Team == Team && w.CommandTrain(s.Castle.Id, UnitType.Peasant))
		{
			return true;
		}
		return false;
	}
    }
}
