using System;
using System.Collections.Generic;

namespace IronCrown.Sim
{
    public sealed partial class SimpleAi
    {
	private bool Production(World w, Situation s)
	{
		PlayerState playerState = w.Players[(int)Team];
		int num = ArmyTargetFor(w);
		// 2026-12-23 F：经济受压/兵力落后时临时提高兵营目标，先保命，不把所有钱压在升级上。
		if (s.AliveMilitary < Math.Max(4, MinArmyToPush / 2) && s.EnemyStrength > s.MyStrength * 1.15f)
			num = Math.Max(num, s.AliveMilitary + 4);
		if (s.Barracks == 0 && playerState.Wood >= 150 && TryBuild(w, BuildingType.Barracks))
		{
			return true;
		}
		int num2 = WantBarracks(w, s.TotalMilitary);
		if (s.Barracks > 0 && s.Barracks < num2 && playerState.Wood >= 150 && TryBuild(w, BuildingType.Barracks))
		{
			return true;
		}
		if (s.Towers < TowerTarget && s.Barracks > 0 && playerState.Stone >= 60 && playerState.Wood >= 100 && TryBuild(w, BuildingType.Tower))
		{
			return true;
		}
		// 2026-12-23 G-1：资源允许时，按敌方来路与矿区位置在关键路线补塔。
		if (TowerTarget > 0 && s.Towers >= TowerTarget && s.Barracks > 0 && playerState.Stone >= 60 && playerState.Wood >= 100
			&& w.Time >= 180f && (w.CountBuildings(Team, BuildingType.Tower) < TowerTarget + 2)
			&& TryBuildStrategicTower(w))
		{
			return true;
		}
		if (TowerTarget > 0 && s.Towers >= TowerTarget && s.Barracks > 0 && playerState.Stone >= 20 && playerState.Wood >= 60 && w.CountBuildings(Team, BuildingType.Watchtower) == 0 && w.Time >= 120f && TryBuild(w, BuildingType.Watchtower))
		{
			return true;
		}
		if (TowerTarget > 0 && s.Towers >= TowerTarget && s.Barracks > 0 && playerState.Stone >= 20 && playerState.Wood >= 60 && IsSurplusRich(w) && w.CountBuildings(Team, BuildingType.Watchtower) == 1 && w.Time >= 300f && TryBuild(w, BuildingType.Watchtower))
		{
			return true;
		}
		// 2026-12-23 G：固定哨——已有分矿仓库后，在其附近补一座瞭望塔侦察矿区/路口。
		if (TowerTarget > 0 && s.Towers >= TowerTarget && s.Barracks > 0 && playerState.Stone >= 20 && playerState.Wood >= 60
			&& w.CountBuildings(Team, BuildingType.Watchtower) < (IsSurplusRich(w) ? 6 : 3) && CountDepots(w) > 0
			&& w.Time >= 240f && TryBuildNearDepotWatchtower(w))
		{
			return true;
		}
		if (w.Time < _upgradeSaveEnd)
		{
			UnitType unitType = PickUpgradeTarget(w);
			if (unitType != 0)
			{
				int level = playerState.UnitLevel[(int)unitType];
				if (playerState.Gold >= Defs.UnitUpgradeGold(level) && playerState.Food >= Defs.UnitUpgradeFood(level) && w.CommandUpgradeUnit(Team, unitType))
				{
					_upgradeSaveEnd = -1f;
					return true;
				}
				if (w.Time >= _upgradeSaveEnd - 0.5f)
				{
					_upgradeSaveEnd = -1f;
					_upgradeRetryAt = w.Time + 45f;
				}
				return false;
			}
			_upgradeSaveEnd = -1f;
		}
		if (s.TotalMilitary >= 8)
		{
			UnitType unitType2 = PickUpgradeTarget(w);
			if (unitType2 != 0)
			{
				int level2 = playerState.UnitLevel[(int)unitType2];
				int num3 = Defs.UnitUpgradeGold(level2);
				int num4 = Defs.UnitUpgradeFood(level2);
				if (playerState.Gold >= num3 && playerState.Food >= num4)
				{
					if (w.CommandUpgradeUnit(Team, unitType2))
					{
						return true;
					}
				}
				else if (w.Time >= _upgradeRetryAt && s.TotalMilitary >= Math.Max(8, num * 3 / 5) && num3 - playerState.Gold <= 130 && num4 - playerState.Food <= 90)
				{
					_upgradeSaveEnd = w.Time + 30f;
					_upgradeRetryAt = w.Time + 150f;
					return false;
				}
			}
		}
		bool flag = s.Peasants < PeasantTargetFor(w) && playerState.Food < 80 && s.TotalMilitary < 8;
		if (s.Barracks > 0 && s.TotalMilitary < num && !flag)
		{
			Building building = null;
			var barracks = w.BuildingsOf(Team, BuildingType.Barracks);
			for (int i = 0; i < barracks.Count; i++)
			{
				Building building2 = barracks[i];
				if (building2.Alive && building2.Complete && building2.Queue.Count < Defs.QueueCapacity && (building == null || building2.Queue.Count < building.Queue.Count))
				{
					building = building2;
				}
			}
			if (building != null)
			{
				UnitType type = ChooseUnit(w, s);
				if (w.CanAfford(Team, type) && w.HasPopRoom(Team, type) && w.CommandTrain(building.Id, type))
				{
					return true;
				}
			}
		}
		if (s.TotalMilitary >= 8 && playerState.Wood > 200 && playerState.Stone >= 80 && s.Castle.Level < 3 && w.CommandUpgradeBuildingAll(Team, s.Castle.Id))
		{
			return true;
		}
		if (s.TotalMilitary >= 8 && playerState.Wood > 200 && playerState.Stone >= 80 && s.Castle.Level >= 3)
		{
			var barracks = w.BuildingsOf(Team, BuildingType.Barracks);
			for (int j = 0; j < barracks.Count; j++)
			{
				Building building3 = barracks[j];
				if (building3.Alive && building3.Complete && building3.Level < 3 && w.CommandUpgradeBuildingAll(Team, building3.Id))
				{
					return true;
				}
			}
		}
		if (s.Castle.Level >= 3 && playerState.Wood > 200 && playerState.Stone >= 80)
		{
			var houses = w.BuildingsOf(Team, BuildingType.House);
			for (int k = 0; k < houses.Count; k++)
			{
				Building building4 = houses[k];
				if (building4.Alive && building4.Complete && building4.Level < 3 && w.CommandUpgradeBuildingAll(Team, building4.Id))
				{
					return true;
				}
			}
		}
		if (s.Castle.Level >= 3 && playerState.Wood > 200 && playerState.Stone >= 80)
		{
			var farms = w.BuildingsOf(Team, BuildingType.Farm);
			for (int l = 0; l < farms.Count; l++)
			{
				Building building5 = farms[l];
				if (building5.Alive && building5.Complete && building5.Level < 3 && w.CommandUpgradeBuildingAll(Team, building5.Id))
				{
					return true;
				}
			}
		}
		if (s.Castle.Level >= 3 && playerState.Wood > 200 && playerState.Stone >= 80)
		{
			var towers = w.BuildingsOf(Team, BuildingType.Tower);
			for (int m = 0; m < towers.Count; m++)
			{
				Building building6 = towers[m];
				if (building6.Alive && building6.Complete && building6.Level < 3 && w.CommandUpgradeBuildingAll(Team, building6.Id))
				{
					return true;
				}
			}
		}
		if (s.Castle.Level >= 3 && playerState.Wood > 200 && playerState.Stone >= 80)
		{
			var watchtowers = w.BuildingsOf(Team, BuildingType.Watchtower);
			for (int n = 0; n < watchtowers.Count; n++)
			{
				Building building7 = watchtowers[n];
				if (building7.Alive && building7.Complete && building7.Level < 3 && w.CommandUpgradeBuildingAll(Team, building7.Id))
				{
					return true;
				}
			}
		}
		return false;
	}
    }
}
