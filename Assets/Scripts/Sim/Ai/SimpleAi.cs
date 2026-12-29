using System;
using System.Collections.Generic;
using System.Text;

namespace IronCrown.Sim {

    public enum AiPhase { Production = 0, Development = 1, Assault = 2 }

public sealed partial class SimpleAi
{
	public enum Posture
	{
		Rush,
		Balanced,
		Turtle
	}

	public struct Snapshot
	{
		public string Stance;

		public string StanceMotto;

		public string StanceDetail;

		public string PhaseName;

		public bool Pushing;

		public float WaitToPush;

		public int Peasants;

		public int Army;

		public int ArmyTarget;

		public int Barracks;

		public int Houses;

		public int Farms;

		public int Towers;

		public int TicksDefend;

		public int TicksEconomy;

		public int TicksProduction;

		public int TicksMilitary;

		public int Intruders;

		public string Plan;

		public bool Scouted;

		public int Attackers;

		public int AtHome;

		public int ScoutState;

		public float ScoutDist;

		public int KnownCavalry;

		public int KnownArchers;

		public int KnownSoldiers;

		public int KnownSpears;

		public int KnownTotal;

		public float IntelAge;

		public float LastEnemyBaseX;

		public float LastEnemyBaseZ;

		public bool HasLastEnemyBase;

		public float LastEnemyFarmX, LastEnemyFarmZ;
		public bool HasEnemyFarm;
		public bool HasEnemyWarehouse;
		public float LastEnemyWarehouseX, LastEnemyWarehouseZ;
		public bool HasEnemyWatchtower;
		public float LastEnemyWatchtowerX, LastEnemyWatchtowerZ;

		public float DistToEnemy;

		public bool AllIn;
	}

	public enum OpeningKind
	{
		Peasant,
		House,
		Farm,
		Barracks,
		Tower,
		Soldier,
		Archer,
		Spearman,
		Cavalry
	}

	public struct OpeningStep
	{
		public float At;

		public OpeningKind Kind;

		public int Count;
	}

	public struct OpeningSpec
	{
		public int Peasants;

		public float BarracksAt;

		public int Farms;

		public int Soldiers;

		public int Peasants2;
	}

	private struct KindOutlook
	{
		public int Points;

		public float Amount;

		public int Gatherers;

		public float NetPerSec;

		public float SecondsLeft;
	}

	private struct WorkerPlan
	{
		public int Farm;

		public int Gold;

		public int Wood;

		public int Stone;

		public float FoodSpend;

		public float GoldSpend;

		public float WoodSpend;

		public float StoneSpend;
	}

	private sealed class Situation
	{
		public Building Castle;

		public int Peasants;

		public int Soldiers;

		public int Archers;

		public int Spears;

		public int Cavalry;

		public int TotalMilitary;

		public int AliveMilitary;

		public int Barracks;

		public int Houses;

		public int Farms;

		public int Towers;

		public int EnemyTowers;

		public const float TowerStrength = 110f;

		public float MyStrength;

		public float EnemyStrength;

		public float EnemyArmyStrength;

		public int HomeIntruders;

		public int IntruderTotal;

		public int IntruderSoldiers;

		public int IntruderArchers;

		public int IntruderSpears;

		public int IntruderCavalry;

		public float IntruderStrength;

		public float HomeStrength;

		public float AllyHomeIntruders;
		public Entity NearestAllyIntruder;
		public float AllyHomeX, AllyHomeZ;
		public bool HasAllyHome;
		public float AllyDistance;
		public float AllyHomeStrength;

		public Entity NearestIntruder;

		public float LastEnemyBaseX;

		public float LastEnemyBaseZ;

		public bool HasLastEnemyBase;

		public float RallyX;

		public float RallyZ;

		public readonly float[] EnemyBySide = new float[3];

		public void Reset()
		{
			Castle = null;
			Peasants = Soldiers = Archers = Spears = Cavalry = 0;
			TotalMilitary = AliveMilitary = Barracks = Houses = Farms = Towers = EnemyTowers = 0;
			MyStrength = EnemyStrength = EnemyArmyStrength = 0f;
			HomeIntruders = IntruderTotal = IntruderSoldiers = IntruderArchers = IntruderSpears = IntruderCavalry = 0;
			IntruderStrength = HomeStrength = 0f;
			AllyHomeIntruders = 0f;
			NearestAllyIntruder = null;
			AllyHomeX = AllyHomeZ = AllyDistance = AllyHomeStrength = 0f;
			HasAllyHome = false;
			NearestIntruder = null;
			LastEnemyBaseX = LastEnemyBaseZ = RallyX = RallyZ = 0f;
			HasLastEnemyBase = false;
			EnemyBySide[0] = EnemyBySide[1] = EnemyBySide[2] = 0f;
		}

		public static Situation Capture(World w, Team team, float defenseRadius, float rallyDist = 10f,
			Situation reuse = null)
		{
			Situation situation = reuse ?? new Situation();
			situation.Reset();
			situation.Castle = w.NearestCastle(team, 0f, 0f);
			if (situation.Castle == null)
			{
				situation.Castle = w.NearestAlliedCastle(team, 0f, 0f);
			}
			if (situation.Castle == null)
			{
				return situation;
			}
			float num = defenseRadius * defenseRadius;
			float[] array = situation.EnemyBySide;
			// 2026-12-23 G：记录队友主城受到入侵，作为 2v2/3v3 协同防守依据。
			Building allyCastle = null;
			var allCastles = w.Castles;
			for (int ab = 0; ab < allCastles.Count; ab++)
			{
				var ac = allCastles[ab];
				if (!ac.Alive || !ac.Complete || ac.Type != BuildingType.Castle) continue;
				if (!w.IsAlly(team, ac.Team) || ac.Team == team) continue;
				if (allyCastle == null || ac.DistTo(situation.Castle) < allyCastle.DistTo(situation.Castle))
					allyCastle = ac;
			}
			if (allyCastle != null)
			{
				situation.HasAllyHome = true;
				situation.AllyHomeX = allyCastle.X;
				situation.AllyHomeZ = allyCastle.Z;
				situation.AllyDistance = allyCastle.DistTo(situation.Castle);
				situation.AllyHomeStrength = 0f;
			}
			situation.Barracks = w.CountBuildings(team, BuildingType.Barracks);
			situation.Houses = w.CountBuildings(team, BuildingType.House);
			situation.Farms = w.CountBuildings(team, BuildingType.Farm);
			situation.Towers = w.CountBuildings(team, BuildingType.Tower);
			for (int t = 0; t < Defs.Buildings.Length; t++)
				CountQueuedUnits(w, team, (BuildingType)t, situation);
			int mySide = w.Alliance[(int)team];
			float nearestIntruderD2 = float.MaxValue;
			float nearestAllyIntruderD2 = float.MaxValue;
			for (int k = 0; k < w.Units.Count; k++)
			{
				Unit unit = w.Units[k];
				if (!unit.Alive || !w.IsActive(unit.Team))
				{
					continue;
				}
				if (w.Alliance[(int)unit.Team] == mySide)
				{
					situation.MyStrength += unit.Hp;
					if (allyCastle != null && unit.Team != team && unit.IsMilitary
						&& unit.DistTo(allyCastle) <= defenseRadius)
						situation.AllyHomeStrength += unit.Hp;
					if (unit.Type == UnitType.Peasant)
					{
						if (unit.Team == team)
						{
							situation.Peasants++;
						}
						continue;
					}
					if (unit.Team == team)
					{
						situation.TotalMilitary++;
						situation.AliveMilitary++;
						switch (unit.Type)
						{
						case UnitType.Archer:
							situation.Archers++;
							break;
						case UnitType.Spearman:
							situation.Spears++;
							break;
						case UnitType.Cavalry:
							situation.Cavalry++;
							break;
						default:
							situation.Soldiers++;
							break;
						}
					}
					float num2 = unit.X - situation.Castle.X;
					float num3 = unit.Z - situation.Castle.Z;
					if (num2 * num2 + num3 * num3 <= num)
					{
						situation.HomeStrength += unit.Hp;
					}
				}
				else
				{
					if (!w.IsFoe(team, unit.Team) || !w.IsVisibleTo(team, unit.X, unit.Z))
					{
						continue;
					}
					situation.EnemyStrength += unit.Hp;
					int num4 = w.Alliance[(int)unit.Team];
					if (num4 >= 0 && num4 < 3)
					{
						array[num4] += unit.Hp;
					}
					float num5 = unit.X - situation.Castle.X;
					float num6 = unit.Z - situation.Castle.Z;
					float homeD2 = num5 * num5 + num6 * num6;
					if (homeD2 <= num)
					{
						situation.HomeIntruders++;
						situation.IntruderTotal++;
						switch (unit.Type)
						{
						case UnitType.Archer:
							situation.IntruderArchers++;
							break;
						case UnitType.Spearman:
							situation.IntruderSpears++;
							break;
						case UnitType.Cavalry:
							situation.IntruderCavalry++;
							break;
						default:
							situation.IntruderSoldiers++;
							break;
						}
						situation.IntruderStrength += unit.Hp;
						if (homeD2 < nearestIntruderD2)
						{
							nearestIntruderD2 = homeD2;
							situation.NearestIntruder = unit;
						}
					}
					else if (allyCastle != null)
					{
						float ax = unit.X - allyCastle.X;
						float az = unit.Z - allyCastle.Z;
						float allyD2 = ax * ax + az * az;
						if (allyD2 <= num)
						{
							situation.AllyHomeIntruders += unit.Hp;
							if (allyD2 < nearestAllyIntruderD2)
							{
								nearestAllyIntruderD2 = allyD2;
								situation.NearestAllyIntruder = unit;
							}
						}
					}
				}
			}
			float num7 = float.MaxValue;
			int num8 = w.Alliance[(int)team];
			for (int l = 0; l < 3; l++)
			{
				if (l == num8)
				{
					continue;
				}
				bool flag = false;
				for (int m = 0; m < w.PlayerCount; m++)
				{
					if (w.Alliance[m] == l)
					{
						flag = true;
						break;
					}
				}
				if (flag && array[l] < num7)
				{
					num7 = array[l];
				}
			}
			if (num7 != float.MaxValue)
			{
				situation.EnemyArmyStrength = num7;
			}
			for (int btSlot = 0; btSlot < Teams.MaxSlots; btSlot++)
			{
				Team enemyTeam = (Team)btSlot;
				if (!w.IsActive(enemyTeam) || w.IsAlly(team, enemyTeam)) continue;
				for (int typeIndex = 0; typeIndex < Defs.Buildings.Length; typeIndex++)
				{
					var list = w.BuildingsOf(enemyTeam, (BuildingType)typeIndex);
					for (int bi = 0; bi < list.Count; bi++)
					{
						Building building2 = list[bi];
						if (!building2.Alive || !w.IsExploredTo(team, building2.X, building2.Z))
							continue;
						if (building2.Type == BuildingType.Tower)
						{
							situation.EnemyTowers++;
						}
						situation.EnemyStrength += building2.Hp * 0.25f;
					}
				}
			}
			Building building3 = NearestFoeCastle(w, team, situation.Castle);
			float num9 = 0f;
			float num10 = 0f;
			if (building3 != null)
			{
				num9 = building3.X - situation.Castle.X;
				num10 = building3.Z - situation.Castle.Z;
				float num11 = (float)Math.Sqrt(num9 * num9 + num10 * num10);
				if (num11 > 0.01f)
				{
					num9 /= num11;
					num10 /= num11;
				}
			}
			situation.RallyX = situation.Castle.X + num9 * rallyDist;
			situation.RallyZ = situation.Castle.Z + num10 * rallyDist;
			return situation;
		}

		private static void CountQueuedUnits(World w, Team team, BuildingType type, Situation situation)
		{
			var list = w.BuildingsOf(team, type);
			for (int i = 0; i < list.Count; i++)
			{
				var building = list[i];
				if (!building.Alive) continue;
				for (int j = 0; j < building.Queue.Count; j++)
				{
					UnitType unitType = building.Queue[j];
					if (unitType == UnitType.Peasant)
					{
						situation.Peasants++;
						continue;
					}
					situation.TotalMilitary++;
					switch (unitType)
					{
					case UnitType.Archer:
						situation.Archers++;
						break;
					case UnitType.Spearman:
						situation.Spears++;
						break;
					case UnitType.Cavalry:
						situation.Cavalry++;
						break;
					default:
						situation.Soldiers++;
						break;
					}
				}
			}
		}

		public static Building NearestFoeCastle(World w, Team team, Building mine)
		{
			Building result = null;
			float num = float.MaxValue;
			var castles = w.Castles;
			for (int i = 0; i < castles.Count; i++)
			{
				Building building = castles[i];
				if (building.Alive && building.Complete && building.Type == BuildingType.Castle && w.IsFoe(team, building.Team))
				{
					float num2 = ((mine != null) ? building.DistTo(mine.X, mine.Z) : building.DistTo(0f, 0f));
					if (num2 < num)
					{
						num = num2;
						result = building;
					}
				}
			}
			return result;
		}
	}

	private sealed class EnemyIntel
	{
		public int Soldiers;

		public int Archers;

		public int Spears;

		public int Cavalry;

		public float LastSeenTime = -9999f;

		public float LastBaseX;

		public float LastBaseZ;

		public bool HasBase;

		public float LastEnemyNodeX;

		public float LastEnemyNodeZ;

		public ResType LastEnemyNodeKind;

		public bool HasEnemyNode;

		public float LastEnemyNodeTime = -9999f;

		// 2026-12-22 C：记录侦察到的敌方关键建筑，供后续目标选择/战略判断使用。
		public int EnemyBarracks, EnemyFarms, EnemyHouses, EnemyWarehouses, EnemyTowers;
		public int EnemyWatchtowers;
		public float LastEnemyFarmX, LastEnemyFarmZ;
		public float LastEnemyWarehouseX, LastEnemyWarehouseZ;
		public float LastEnemyWatchtowerX, LastEnemyWatchtowerZ;
		public bool HasEnemyFarm, HasEnemyWarehouse, HasEnemyWatchtower;
		public bool SawEnemyCastle;
		public float LastEnemyCastleX, LastEnemyCastleZ;
		public float LastEnemyBuildingSeenTime = -9999f;
		public float EnemyArmyDirX, EnemyArmyDirZ;
		public float EnemyArmyLastX, EnemyArmyLastZ;
		public float EnemyArmyMovedAt = -9999f;
		public bool HasEnemyArmyDir;

		public int Total => Soldiers + Archers + Spears + Cavalry;

		public bool IsFresh(float now, float window)
		{
			return now - LastSeenTime <= window;
		}

		public void Reset()
		{
			Soldiers = (Archers = (Spears = (Cavalry = 0)));
			LastSeenTime = -9999f;
			HasBase = false;
			LastBaseX = (LastBaseZ = 0f);
			HasEnemyNode = false;
			LastEnemyNodeX = (LastEnemyNodeZ = 0f);
			LastEnemyNodeTime = -9999f;
			EnemyBarracks = EnemyFarms = EnemyHouses = EnemyWarehouses = EnemyTowers = EnemyWatchtowers = 0;
			HasEnemyFarm = HasEnemyWarehouse = HasEnemyWatchtower = false;
			LastEnemyFarmX = LastEnemyFarmZ = 0f;
			LastEnemyWarehouseX = LastEnemyWarehouseZ = 0f;
			LastEnemyWatchtowerX = LastEnemyWatchtowerZ = 0f;
			SawEnemyCastle = false;
			LastEnemyCastleX = LastEnemyCastleZ = 0f;
			LastEnemyBuildingSeenTime = -9999f;
			HasEnemyArmyDir = false;
			EnemyArmyDirX = EnemyArmyDirZ = 0f;
			EnemyArmyMovedAt = -9999f;
			EnemyArmyLastX = EnemyArmyLastZ = 0f;
		}

		public void Observe(World w, Team foe, float x, float z, float radius, float now, int selfId = -1)
		{
			float num = radius * radius;
			int num2 = 0;
			int num3 = 0;
			int num4 = 0;
			int num5 = 0;
			for (int i = 0; i < w.Units.Count; i++)
			{
				Unit unit = w.Units[i];
				if (!unit.Alive || unit.Team != foe || !unit.IsMilitary)
				{
					continue;
				}
				float num6 = unit.X - x;
				float num7 = unit.Z - z;
				bool num8 = num6 * num6 + num7 * num7 <= num;
				bool flag = selfId >= 0 && unit.TargetId == selfId;
				if (num8 || flag)
				{
					switch (unit.Type)
					{
					case UnitType.Archer:
						num3++;
						break;
					case UnitType.Spearman:
						num4++;
						break;
					case UnitType.Cavalry:
						num5++;
						break;
					default:
						num2++;
						break;
					}
				}
			}
			if (num2 + num3 + num4 + num5 == 0)
			{
				return;
			}
			bool flag2 = false;
			if (HasBase)
			{
				float num9 = x - LastBaseX;
				float num10 = z - LastBaseZ;
				flag2 = num9 * num9 + num10 * num10 > 1296f;
			}
			if (!HasBase || flag2)
			{
				float num11 = 0f;
				float num12 = 0f;
				int num13 = 0;
				for (int j = 0; j < w.Units.Count; j++)
				{
					Unit unit2 = w.Units[j];
					if (unit2.Alive && unit2.Team == foe && unit2.IsMilitary)
					{
						float num14 = unit2.X - x;
						float num15 = unit2.Z - z;
						if (!(num14 * num14 + num15 * num15 > num) || (selfId >= 0 && unit2.TargetId == selfId))
						{
							num11 += unit2.X;
							num12 += unit2.Z;
							num13++;
						}
					}
				}
				if (num13 > 0)
				{
					LastBaseX = num11 / (float)num13;
					LastBaseZ = num12 / (float)num13;
					HasBase = true;
				}
			}
			if (num2 > Soldiers)
			{
				Soldiers = num2;
			}
			if (num3 > Archers)
			{
				Archers = num3;
			}
			if (num4 > Spears)
			{
				Spears = num4;
			}
			if (num5 > Cavalry)
			{
				Cavalry = num5;
			}
			// 2026-12-22 C：记录敌方主力最近一次移动方向（由前后两次观测中心的差计算）。
			float ex = 0f, ez = 0f;
			int ec = 0;
			for (int m = 0; m < w.Units.Count; m++)
			{
				Unit eu = w.Units[m];
				if (!eu.Alive || eu.Team != foe || !eu.IsMilitary) continue;
				float edx = eu.X - x, edz = eu.Z - z;
				if (edx * edx + edz * edz > num) continue;
				ex += eu.X; ez += eu.Z; ec++;
			}
			if (ec > 0)
			{
				ex /= ec; ez /= ec;
				if (HasEnemyArmyDir)
				{
					float mdx = ex - EnemyArmyLastX, mdz = ez - EnemyArmyLastZ;
					float ml = (float)Math.Sqrt(mdx * mdx + mdz * mdz);
					if (ml > 2f)
					{
						EnemyArmyDirX = mdx / ml;
						EnemyArmyDirZ = mdz / ml;
						HasEnemyArmyDir = true;
						EnemyArmyMovedAt = now;
					}
				}
				EnemyArmyLastX = ex; EnemyArmyLastZ = ez;
				if (EnemyArmyMovedAt > 0f) HasEnemyArmyDir = true;
			}
				// 2026-12-22 C：建筑侦察记忆（只记录当前侦察范围内的建筑，退出后保留上一轮数据）。
				int countBarracks = 0, countFarms = 0, countHouses = 0, countWarehouses = 0, countTowers = 0, countWatchtowers = 0;
				for (int k = 0; k < w.Buildings.Count; k++)
				{
					Building b = w.Buildings[k];
					if (!b.Alive || b.Team != foe) continue;
					float bx = b.X - x, bz = b.Z - z;
					if (bx * bx + bz * bz > num) continue;
					switch (b.Type)
					{
						case BuildingType.Castle:
							SawEnemyCastle = true;
							LastEnemyCastleX = b.X;
							LastEnemyCastleZ = b.Z;
							break;
						case BuildingType.Barracks: countBarracks++; break;
						case BuildingType.Farm:
							countFarms++;
							HasEnemyFarm = true;
							LastEnemyFarmX = b.X;
							LastEnemyFarmZ = b.Z;
							break;
						case BuildingType.House: countHouses++; break;
						case BuildingType.Warehouse:
							countWarehouses++;
							HasEnemyWarehouse = true;
							LastEnemyWarehouseX = b.X;
							LastEnemyWarehouseZ = b.Z;
							break;
						case BuildingType.Tower: countTowers++; break;
						case BuildingType.Watchtower:
							countWatchtowers++;
							HasEnemyWatchtower = true;
							LastEnemyWatchtowerX = b.X;
							LastEnemyWatchtowerZ = b.Z;
							break;
					}
				}
				if (countBarracks > EnemyBarracks) EnemyBarracks = countBarracks;
				if (countFarms > EnemyFarms) EnemyFarms = countFarms;
				if (countHouses > EnemyHouses) EnemyHouses = countHouses;
				if (countWarehouses > EnemyWarehouses) EnemyWarehouses = countWarehouses;
				if (countTowers > EnemyTowers) EnemyTowers = countTowers;
				if (countWatchtowers > EnemyWatchtowers) EnemyWatchtowers = countWatchtowers;
				if (countBarracks + countFarms + countHouses + countWarehouses + countTowers + countWatchtowers > 0)
					LastEnemyBuildingSeenTime = now;
				LastSeenTime = now;
		}
	}

	public int DesiredPeasants = 10;

	public int DesiredArmy = 14;

	public float PeasantRampSeconds = 45f;

	public int PeasantTargetCap = 22;

	public float FirstPushAt = -1f;

	public int PushCount;

	public int TowerTarget = 1;

	private float _upgradeSaveEnd = -1f;

	private float _upgradeRetryAt;

	public float ScoutInterval = 45f;

	public int BarracksTwoAtArmy = 14;

	public int MinArmyToPush = 8;

	public const int MaxArmyTarget = 60;

	public const int MaxPeasantTarget = 24;

	private const int MaxHouses = 10;

	private const int RichMaxHouses = 20;

	public const int MaxBarracks = 3;

	public int BarracksCap = 2;

	public int UpgradeMinCount = 6;

	public float PushAdvantage = 1.25f;

	public bool HoldAttacks;

	public float DefenseRadius = 22f;

	public float RecallRadius = 34f;

	private float _thinkTimer;

	private float _rebalanceTimer;

	private float _pushCooldown;

	private int _defendMode;

	private float _defendHold;

	private int _defendTargetId = -1;

	private readonly HashSet<int> _defendOrdered = new HashSet<int>();

	private float _defendReissue = 3f;
	private int _allySupportCap = 3;

	private readonly List<int> _defendIds = new List<int>(32);

	private const float HoldRatio = 0.9f;

	private const float ChaseRatio = 1.35f;

	private const float DefendHoldSeconds = 3f;

	// 2026-12-24：主攻方向的迟滞。换目标至少要 25% 的评分优势，并且换过去后锁定 30 秒
	// （AI 每 25 秒重选一次，所以至少会连续两次选同一个方向）。
	private const float RaidSwitchMargin = 1.25f;

	private const float RaidTargetLockSeconds = 30f;

	// 2026-12-24：集火目标也不能 4 秒一换。优先保留当前目标，除非新目标高 25% 以上且锁定已过。
	private const float FocusSwitchMargin = 1.25f;

	private const float FocusTargetLockSeconds = 8f;

	private bool _pushing;

	private bool _allIn;

	private UnitType _planPrimary = UnitType.Soldier;

	private UnitType _planSecondary = UnitType.Archer;

	private float _planTimer;

	// 2026-12-25：0.243 只错开了思考相位；BuildPlan/Rebalance 仍是全部 AI 同拍。
	// 首次调用保持原拍（不改变开局第一判），之后按槽位给下一个周期加一次性相位偏移，
	// 让后面每 30s/3s 的峰值自然散开；0/1 号槽偏移为 0，保持单 AI/玩家槽的旧节奏。
	private float _planStagger;
	private float _rebalanceStagger;
	private bool _planPhasePending = true;
	private bool _rebalancePhasePending = true;

	private readonly List<Unit> _ownPeasants = new List<Unit>(64);

	private float _pushStrengthAtStart;

	private float _waitingToPush;

	private float _pushElapsed;

	private float _scoutTimer;

	private int _scoutUnitId = -1;

	public int ScoutDispatches;

	private bool _scoutLost;

	private readonly EnemyIntel _intel = new EnemyIntel();
	private readonly Situation _situation = new Situation();

	// 轻量情报读取：小地图只需要最后已知的几个点，不必为每个 AI 调 Capture() 再做全量扫描/字符串。
	public bool IntelHasEnemyFarm { get { return _intel.HasEnemyFarm; } }
	public float IntelEnemyFarmX { get { return _intel.LastEnemyFarmX; } }
	public float IntelEnemyFarmZ { get { return _intel.LastEnemyFarmZ; } }
	public bool IntelHasEnemyWarehouse { get { return _intel.HasEnemyWarehouse; } }
	public float IntelEnemyWarehouseX { get { return _intel.LastEnemyWarehouseX; } }
	public float IntelEnemyWarehouseZ { get { return _intel.LastEnemyWarehouseZ; } }
	public bool IntelHasEnemyWatchtower { get { return _intel.HasEnemyWatchtower; } }
	public float IntelEnemyWatchtowerX { get { return _intel.LastEnemyWatchtowerX; } }
	public float IntelEnemyWatchtowerZ { get { return _intel.LastEnemyWatchtowerZ; } }

	private readonly int _persona;

	public Team Team;

	private bool _postureChosen;

	private float _woundThreshold = 0.35f;

	public bool AllowHarass = true;

	public float RallyDistance = 10f;


	public AiPhase Phase;

	public int TicksDefend;

	public int TicksEconomy;

	public int TicksProduction;

	public int TicksMilitary;

	public int TicksOpening;

	/// <summary>2026-12-25：真正进入 0.5 秒思考的次数（探针用，验证错峰）。</summary>
	public int ThinkCount;
	public int PlanCount, RebalanceCount;
	public bool IsPushing => _pushing;
	// P0 观测（只增不减，只给探针看）：每次调用计数，用于判断 AI 热查询的频度。
	public long CallsIsHomeGuard, CallsPickFocusTarget;

	private readonly float[] _weight = new float[5];

	private float _expandTimer = 30f;

	private float _harassTimer = 20f;

	private readonly List<int> _harassIds = new List<int>(4);

	private readonly List<int> _farmersHiding = new List<int>(32);

	private readonly List<int> _hidingNow = new List<int>(32);

	private readonly List<int> _woundedIds = new List<int>(16);

	private readonly HashSet<int> _sentHome = new HashSet<int>();

	public bool FocusFire = true;

	private int _focusTargetId = -1;

	private float _focusLockUntil;

	private float _focusTimer;
	private readonly Dictionary<int, int> _focusAssigned = new Dictionary<int, int>(64);

	private int _raidTargetId = -1;

	private float _raidLockUntil;

	private readonly HashSet<int> _reinforcedIds = new HashSet<int>();
	private readonly HashSet<int> _homeGuardIds = new HashSet<int>();
	private readonly HashSet<int> _harassSquad = new HashSet<int>();
	private float _harassRetreatAt;

	private float _reinforceReissue;

	private readonly List<int> _armyIds = new List<int>(64);
	private int _homeGuardSeed;

	public readonly List<OpeningStep> Opening = new List<OpeningStep>(8);

	public float OpeningUntil = 210f;

	public bool UseOpening = true;

	public float OpeningFinishedAt = -1f;

	private int _openingIndex;

	/// <summary>按敌方侦察结果切换到防守/快攻分支的标记，避免反复重设开局表。</summary>
	private int _openingStrategy;
	private bool _enemyEarlyRushSeen;
	private bool _enemyTurtleSeen;

	private float _openingBlocked;

	public OpeningSpec Spec;

	private static readonly OpeningStep[] BalancedSteps = new OpeningStep[3]
	{
		new OpeningStep
		{
			Kind = OpeningKind.House,
			Count = 1
		},
		new OpeningStep
		{
			Kind = OpeningKind.Farm,
			Count = 2
		},
		new OpeningStep
		{
			Kind = OpeningKind.Soldier,
			Count = 4
		}
	};

	private readonly KindOutlook[] _outlook = new KindOutlook[3];

	private const float PlanWindow = 120f;

	private const float GatherEfficiency = 0.62f;

	private const float FarmWorkerEffective = 0.4f;

	private const float RetentionRadius = 22f;

	public bool HasScouted
	{
		get
		{
			if (_intel.IsFresh(0f, float.MaxValue))
			{
				return _intel.Total > 0;
			}
			return false;
		}
	}

	public int KnownEnemyCavalry => _intel.Cavalry;

	public int KnownEnemyArchers => _intel.Archers;

	public int KnownEnemySoldiers => _intel.Soldiers;

	public int KnownEnemySpears => _intel.Spears;

	public Posture Stance { get; private set; }

	public string StanceName => Stance switch
	{
		Posture.Rush => "激进", 
		Posture.Turtle => "龟缩", 
		_ => "均衡", 
	};

	public string StanceMotto => Stance switch
	{
		Posture.Rush => "抢节奏：少农民、早出兵、不修塔", 
		Posture.Turtle => "攒优势：多农民、三座塔、晚出兵", 
		_ => "均衡：按对手配比打，不冒进", 
	};

	public string StanceDetail => "农民 " + DesiredPeasants + "→" + PeasantTargetCap + "\u3000进攻 " + MinArmyToPush + " 兵 / 优势 " + (int)(PushAdvantage * 100f) + "%\u3000箭塔 " + TowerTarget + "\u3000侦察 " + (int)ScoutInterval + " 秒";

	public int HarassCount { get; private set; }

	public int RaidTargetId => _raidTargetId;

	public float RaidLockUntil => _raidLockUntil;

	private bool SavingForUpgrade(World w)
	{
		if (w != null)
		{
			return w.Time < _upgradeSaveEnd;
		}
		return false;
	}

	public int ArmyTargetFor(World w)
	{
		if (w == null)
		{
			return DesiredArmy;
		}
		PlayerState playerState = w.Players[(int)Team];
		int num = 0;
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.Team == Team && unit.Type == UnitType.Peasant)
			{
				num++;
			}
		}
		int num2 = playerState.PopCap - num;
		int val = 6 + (int)(w.Time / 15f);
		int value = Math.Min(num2, val);
		if (IsSurplusRich(w))
		{
			value = num2;
			return Math.Max(4, value);
		}
		return Math.Clamp(value, 4, 60);
	}

	private bool IsSurplusRich(World w)
	{
		PlayerState playerState = w.Players[(int)Team];
		if ((float)playerState.Gold >= 900f && (float)playerState.Wood >= 900f)
		{
			return (float)playerState.Food >= 900f;
		}
		return false;
	}

	public int PeasantTargetFor(World w)
	{
		if (w == null)
		{
			return DesiredPeasants;
		}
		int val = DesiredPeasants + (int)(w.Time / Math.Max(10f, PeasantRampSeconds));
		val = Math.Min(val, PeasantTargetCap);
		PlayerState playerState = w.Players[(int)Team];
		int num = s_Peasants(w);
		val = Math.Min(val, Math.Max(6, playerState.PopCap - 6));
		if (playerState.Food < 60)
		{
			val = Math.Min(val, num + 1);
		}
		return Math.Max(val, 0);
	}

	private int s_Peasants(World w)
	{
		int num = 0;
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.Team == Team && unit.Type == UnitType.Peasant)
			{
				num++;
			}
		}
		return num;
	}

	private int FarmTargetFor(World w)
	{
		int num = PeasantTargetFor(w);
		if (num >= 16)
		{
			return 6;
		}
		if (num >= 13)
		{
			return 5;
		}
		return 4;
	}

	public int HouseTargetFor(World w)
	{
		if (w == null)
		{
			return 0;
		}
		PlayerState playerState = w.Players[(int)Team];
		int num = Math.Max(PeasantTargetFor(w) + ArmyTargetFor(w) + 2, (int)((float)playerState.PopCap * 0.85f));
		int num2 = s_Houses(w);
		int num3 = playerState.PopCap - 10 * num2;
		if (num3 < 0)
		{
			num3 = 0;
		}
		int num4 = num - num3;
		int num5 = ((num4 > 0) ? Math.Min(MaxHousesFor(w), (num4 + 9) / 10) : 0);
		if (num5 == 0 && playerState.Pop + w.QueuedPop(Team) >= playerState.PopCap - 1 && num2 < MaxHousesFor(w))
		{
			num5 = Math.Min(MaxHousesFor(w), num2 + 1);
		}
		return num5;
	}

	private int s_Houses(World w)
	{
		int num = 0;
		var houses = w.BuildingsOf(Team, BuildingType.House);
		for (int i = 0; i < houses.Count; i++)
		{
			Building building = houses[i];
			if (building.Alive && building.Complete)
			{
				num++;
			}
		}
		return num;
	}

	private int MaxHousesFor(World w)
	{
		if (!IsSurplusRich(w))
		{
			return 10;
		}
		return 20;
	}

	private static float ThinkStep()
	{
		float value = SimTuning.AiThinkInterval;
		return value > 0.01f ? value : 0.5f;
	}

	public SimpleAi(Team team, int persona = 0)
	{
		Team = team;
		_persona = persona;
		// 2026-12-25：槽位 2 起按队伍错开一个思考周期的 10 个相位，
		// 让 14 个 AI 的思考不再挤在同一个 tick；之后恢复 AiThinkInterval。
		// 0/1 号槽不延迟：1v1 只有 1 号槽 AI，保持原来第一拍就思考；0 号槽正常是玩家（探针可能挂 AI）。
		int slot = (int)team;
		int phase = slot <= 1 ? 0 : (slot - 1) % 10;
		// 相位取相邻 tick 的中点，避免边界浮点误差把相邻 AI 挤进同一 tick；周期随性能模式缩放。
		_thinkTimer = phase == 0 ? 0f : (phase + 0.5f) * ThinkStep() / 10f;
		// 计划/补人的相位用槽位 1..14 的独立偏移，避免槽位 11–15 与 1–5 共用思考槽相位而再次撞拍。
		int timerPhase = slot <= 1 ? 0 : slot - 1;
		_planStagger = timerPhase * 0.2f;
		_rebalanceStagger = timerPhase * 0.1f;
	}

	private void ChoosePosture(World w)
	{
		_postureChosen = true;
		if (_persona > 0)
		{
			Stance = (Posture)Math.Clamp(_persona - 1, 0, 2);
			ApplyStance();
			return;
		}
		Building building = w.NearestCastle(Team, 0f, 0f);
		if (building != null)
		{
			int stance = Math.Abs((int)(building.X * 31f) ^ (int)(building.Z * 17f)) % 3;
			Stance = (Posture)stance;
			ApplyStance();
		}
	}

	private void ApplyStance()
	{
		float num;
		float num2;
		float num3;
		float num4;
		float num5;
		OpeningSpec opening;
		switch (Stance)
		{
		case Posture.Rush:
		{
			DesiredPeasants = 8;
			PeasantRampSeconds = 75f;
			BarracksTwoAtArmy = 10;
			DefenseRadius = 18f;
			RecallRadius = 28f;
			num = 0.625f;
			num2 = 0.8f;
			num3 = 0.72727275f;
			num4 = 0f;
			num5 = 2f / 3f;
			OpeningSpec openingSpec = default(OpeningSpec);
			openingSpec.Peasants = 7;
			openingSpec.BarracksAt = 60f;
			openingSpec.Farms = 3;
			openingSpec.Soldiers = 6;
			openingSpec.Peasants2 = 10;
			opening = openingSpec;
			break;
		}
		case Posture.Turtle:
		{
			DesiredPeasants = 12;
			PeasantRampSeconds = 40f;
			BarracksTwoAtArmy = 18;
			DefenseRadius = 26f;
			RecallRadius = 42f;
			num = 1.375f;
			num2 = 1.16f;
			num3 = 1.0909091f;
			num4 = 3f;
			num5 = 1.3333334f;
			OpeningSpec openingSpec = default(OpeningSpec);
			openingSpec.Peasants = 12;
			openingSpec.BarracksAt = 30f;
			openingSpec.Farms = 4;
			openingSpec.Soldiers = 6;
			openingSpec.Peasants2 = 20;
			opening = openingSpec;
			break;
		}
		default:
		{
			DesiredPeasants = 10;
			PeasantRampSeconds = 45f;
			BarracksTwoAtArmy = 14;
			DefenseRadius = 22f;
			RecallRadius = 34f;
			num = 1f;
			num2 = 1f;
			num3 = 1f;
			num4 = 1f;
			num5 = 1f;
			OpeningSpec openingSpec = default(OpeningSpec);
			openingSpec.Peasants = 12;
			openingSpec.BarracksAt = 60f;
			openingSpec.Farms = 2;
			openingSpec.Soldiers = 4;
			openingSpec.Peasants2 = 16;
			opening = openingSpec;
			break;
		}
		}
		SetOpening(opening);
		if (Stance == Posture.Balanced)
		{
			SetOpeningSteps(BalancedSteps);
		}
		ApplyHealPolicy();
		MinArmyToPush = Math.Max(1, (int)Math.Round((float)SimTuning.AiMinArmyToPush * num));
		PushAdvantage = Math.Max(0.5f, SimTuning.AiPushAdvantage * num2);
		PeasantTargetCap = Math.Max(DesiredPeasants, (int)Math.Round((float)SimTuning.AiPeasantTargetCap * num3));
		TowerTarget = Math.Max(0, (int)Math.Round((float)SimTuning.AiTowerTarget * num4));
		ScoutInterval = Math.Max(20f, SimTuning.AiScoutInterval * num5);
	}

	private void ApplyHealPolicy()
	{
		switch (SimTuning.HealMode)
		{
		case 0:
			_woundThreshold = 0.5f;
			AllowHarass = false;
			RallyDistance = 10f;
			PushAdvantage *= 1.1f;
			break;
		case 2:
			_woundThreshold = 0.4f;
			AllowHarass = true;
			RallyDistance = 6f;
			PushAdvantage *= 1.05f;
			break;
		default:
			_woundThreshold = 0.35f;
			AllowHarass = true;
			RallyDistance = 6f;
			break;
		}
	}

	public void ForceStance(Posture stance)
	{
		Stance = stance;
		_postureChosen = true;
		ApplyStance();
	}

	public void Tick(World w, float dt)
	{
		if (!_postureChosen)
		{
			ChoosePosture(w);
		}
		_pushCooldown -= dt;
		_planTimer -= dt;
		if (_planTimer <= 0f)
		{
			_planTimer = 30f + (_planPhasePending ? _planStagger : 0f);
			_planPhasePending = false;
			PlanCount++;
			BuildPlan(w, w.Time);
		}
		_rebalanceTimer -= dt;
		if (_rebalanceTimer <= 0f)
		{
			_rebalanceTimer = 3f + (_rebalancePhasePending ? _rebalanceStagger : 0f);
			_rebalancePhasePending = false;
			RebalanceCount++;
			RebalanceGatherers(w);
		}
		_thinkTimer -= dt;
		if (_thinkTimer > 0f)
		{
			return;
		}
		_thinkTimer = ThinkStep();
		ThinkCount++;
		Situation situation = Situation.Capture(w, Team, DefenseRadius, RallyDistance, _situation);
		if (situation.Castle == null)
		{
			return;
		}
		UpdatePhase(situation);
		UpdateScouting(w, situation);
		if (Defend(w, situation))
		{
			TicksDefend++;
			if (!HoldAttacks && situation.Barracks > 0 && situation.AliveMilitary < ArmyTargetFor(w) && Production(w, situation))
			{
				TicksProduction++;
			}
			return;
		}
		bool flag = false;
			if (OpeningActive(w))
			{
				AdaptOpeningStrategy(w, situation);
				flag = StepOpening(w, situation);
			if (flag)
			{
				TicksOpening++;
			}
		}
		if (!flag)
		{
			if (Economy(w, situation))
			{
				TicksEconomy++;
			}
			else if (Production(w, situation))
			{
				TicksProduction++;
			}
		}
		TicksMilitary++;
		Military(w, situation);
	}

	private static int CountCompleteBuildings(World w, Team team, BuildingType type)
	{
		var list = w.BuildingsOf(team, type);
		int count = 0;
		for (int i = 0; i < list.Count; i++)
		{
			var b = list[i];
			if (b.Alive && b.Complete) count++;
		}
		return count;
	}

	public Snapshot Capture(World w)
	{
		Snapshot result = default(Snapshot);
		result.Stance = StanceName;
		result.StanceMotto = StanceMotto;
		result.StanceDetail = StanceDetail;
		result.PhaseName = ((Phase == AiPhase.Production) ? "生产" : ((Phase == AiPhase.Development) ? "发展" : "进攻"));
		result.Pushing = _pushing;
		result.AllIn = _allIn;
		result.WaitToPush = _waitingToPush;
		result.Plan = PlanText();
		result.Scouted = HasScouted;
		result.KnownCavalry = KnownEnemyCavalry;
		result.KnownArchers = KnownEnemyArchers;
		result.KnownSoldiers = KnownEnemySoldiers;
		result.KnownSpears = KnownEnemySpears;
		result.KnownTotal = result.KnownCavalry + result.KnownArchers + result.KnownSoldiers + result.KnownSpears;
		result.IntelAge = ((w != null && _intel.Total > 0) ? (w.Time - _intel.LastSeenTime) : (-1f));
		result.LastEnemyBaseX = (_intel.HasBase ? _intel.LastBaseX : 0f);
		result.LastEnemyBaseZ = (_intel.HasBase ? _intel.LastBaseZ : 0f);
		result.HasLastEnemyBase = _intel.HasBase;
		result.HasEnemyFarm = _intel.HasEnemyFarm;
		result.LastEnemyFarmX = _intel.LastEnemyFarmX;
		result.LastEnemyFarmZ = _intel.LastEnemyFarmZ;
		result.HasEnemyWarehouse = _intel.HasEnemyWarehouse;
		result.LastEnemyWarehouseX = _intel.LastEnemyWarehouseX;
		result.LastEnemyWarehouseZ = _intel.LastEnemyWarehouseZ;
		result.HasEnemyWatchtower = _intel.HasEnemyWatchtower;
		result.LastEnemyWatchtowerX = _intel.LastEnemyWatchtowerX;
		result.LastEnemyWatchtowerZ = _intel.LastEnemyWatchtowerZ;
		result.TicksDefend = TicksDefend;
		result.TicksEconomy = TicksEconomy;
		result.TicksProduction = TicksProduction;
		result.TicksMilitary = TicksMilitary;
		result.ArmyTarget = ArmyTargetFor(w);
		if (w != null)
		{
			result.Barracks = CountCompleteBuildings(w, Team, BuildingType.Barracks);
			result.Houses = CountCompleteBuildings(w, Team, BuildingType.House);
			result.Farms = CountCompleteBuildings(w, Team, BuildingType.Farm);
			result.Towers = CountCompleteBuildings(w, Team, BuildingType.Tower);
			for (int j = 0; j < w.Units.Count; j++)
			{
				Unit unit = w.Units[j];
				if (unit.Alive && unit.Team == Team)
				{
					if (unit.Type == UnitType.Peasant)
					{
						result.Peasants++;
					}
					else
					{
						result.Army++;
					}
				}
			}
			Building building2 = w.NearestCastle(Team, 0f, 0f);
			Building building3 = NearestFoeCastle(w);
			result.DistToEnemy = ((building2 != null && building3 != null) ? building2.DistTo(building3.X, building3.Z) : (-1f));
			if (building2 != null)
			{
				for (int k = 0; k < w.Units.Count; k++)
				{
					Unit unit2 = w.Units[k];
					if (unit2.Alive && unit2.Team == Team && unit2.IsMilitary)
					{
						if (unit2.DistTo(building2.X, building2.Z) > 24f)
						{
							result.Attackers++;
						}
						else
						{
							result.AtHome++;
						}
					}
				}
			}
			result.ScoutState = ((_scoutUnitId >= 0) ? 1 : (_scoutLost ? 2 : 0));
			result.ScoutDist = -1f;
			if (_scoutUnitId >= 0 && building2 != null && w.GetEntity(_scoutUnitId) is Unit { Alive: not false } unit3)
			{
				result.ScoutDist = unit3.DistTo(building2.X, building2.Z);
			}
			if (building2 != null)
			{
				for (int l = 0; l < w.Units.Count; l++)
				{
					Unit unit4 = w.Units[l];
					if (unit4.Alive && unit4.IsMilitary && w.IsFoe(Team, unit4.Team) && w.IsVisibleTo(Team, unit4.X, unit4.Z) && unit4.DistTo(building2.X, building2.Z) <= DefenseRadius)
					{
						result.Intruders++;
					}
				}
			}
		}
		return result;
	}

	public void DebugObserve(World w, float x, float z, float radius, int selfId = -1)
	{
		if (w != null)
		{
			_intel.Observe(w, PrimaryFoe(w), x, z, radius, w.Time, selfId);
		}
	}

	public void DebugClearIntel()
	{
		_intel.Reset();
		_homeGuardIds.Clear();
		_harassSquad.Clear();
	}

	/// <summary>测试/诊断：让 AI 按当前世界重新选一次主攻目标，验证迟滞与锁定。</summary>
	public Building DebugPickAttackTarget(World w)
	{
		if (w == null) return null;
		Situation s = Situation.Capture(w, Team, DefenseRadius, RallyDistance, _situation);
		if (s.Castle == null) return null;
		return PickAttackTarget(w, s);
	}

	/// <summary>测试/诊断：按给定军队中心和半径重新选集火目标，验证迟滞与锁定。</summary>
	public Unit DebugPickFocusTarget(World w, float cx, float cz, float radius)
	{
		if (w == null) return null;
		Unit best = PickFocusTarget(w, cx, cz, radius, out float bestScore, out float currentScore);
		Unit current = _focusTargetId >= 0 ? w.GetEntity(_focusTargetId) as Unit : null;
		if (current != null && current.Alive && currentScore > 0f
			&& best != null && best.Id != current.Id)
		{
			if (w.Time < _focusLockUntil || bestScore < currentScore * FocusSwitchMargin)
				return current;
		}
		if (best == null)
		{
			_focusTargetId = -1;
			return null;
		}
		if (best.Id != _focusTargetId)
		{
			_focusTargetId = best.Id;
			_focusLockUntil = w.Time + FocusTargetLockSeconds;
		}
		return best;
	}

	/// <summary>测试/诊断：把单位标记为撤回主城，或直接调用 AI 的攻击移动选集。</summary>
	public void DebugMarkRetreating(int unitId)
	{
		_sentHome.Add(unitId);
	}

	public void DebugAttackMoveArmy(World w, float x, float z)
	{
		AttackMoveArmy(w, x, z);
	}

	public void DebugMoveArmy(World w, float x, float z)
	{
		MoveArmy(w, x, z);
	}

	public string Diag(World w)
	{
		Building building = NearestFoeCastle(w);
		int num = 0;
		float num2 = 0f;
		float num3 = 0f;
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.Team == Team && unit.IsMilitary)
			{
				num++;
				num2 += unit.X;
				num3 += unit.Z;
			}
		}
		if (num > 0)
		{
			num2 /= (float)num;
			num3 /= (float)num;
		}
		float num4 = -1f;
		if (building != null && num > 0)
		{
			float num5 = building.X - num2;
			float num6 = building.Z - num3;
			num4 = (float)Math.Sqrt(num5 * num5 + num6 * num6);
		}
		return "pushing=" + _pushing + " 军队=" + num + " 距敌城=" + num4.ToString("F0") + "m 等待=" + _waitingToPush.ToString("F0") + "s";
	}

	private void UpdatePhase(Situation s)
	{
		if (_pushing || _allIn || s.AliveMilitary >= DesiredArmy)
		{
			Phase = AiPhase.Assault;
		}
		else if (s.Barracks > 0 && s.Peasants >= 6)
		{
			Phase = AiPhase.Development;
		}
		else
		{
			Phase = AiPhase.Production;
		}
	}



	private void BuildPlan(World w, float now)
	{
		for (int i = 0; i < _weight.Length; i++)
		{
			_weight[i] = 0f;
		}
		int num;
		int num2;
		if (_intel.IsFresh(now, 90f))
		{
			num = ((_intel.Total > 0) ? 1 : 0);
			if (num != 0)
			{
				num2 = 1;
				goto IL_0071;
			}
		}
		else
		{
			num = 0;
		}
		num2 = ((_intel.Total > 0 && _intel.IsFresh(now, 240f)) ? 1 : 0);
		goto IL_0071;
		IL_0071:
		bool flag = (byte)num2 != 0;
		float num3 = ((num != 0) ? 1f : 0.5f);
		float[] array = new float[5];
		if (flag)
		{
			float num4 = num3 / (float)Math.Max(1, _intel.Total);
			array[1] = (float)_intel.Soldiers * num4;
			array[2] = (float)_intel.Archers * num4;
			array[3] = (float)_intel.Spears * num4;
			array[4] = (float)_intel.Cavalry * num4;
		}
		float[] array2 = new float[5];
		Building building = w.NearestCastle(Team, 0f, 0f);
		int num5 = 0;
		int num6 = 0;
		int num7 = 0;
		int num8 = 0;
		int num9 = 0;
		if (building != null)
		{
			for (int j = 0; j < w.Units.Count; j++)
			{
				Unit unit = w.Units[j];
				if (unit.Alive && unit.IsMilitary && w.IsFoe(Team, unit.Team) && !(unit.DistTo(building.X, building.Z) > DefenseRadius))
				{
					num9++;
					if (unit.Type == UnitType.Archer)
					{
						num6++;
					}
					else if (unit.Type == UnitType.Spearman)
					{
						num7++;
					}
					else if (unit.Type == UnitType.Cavalry)
					{
						num8++;
					}
					else
					{
						num5++;
					}
				}
			}
		}
		bool flag2 = num9 >= 2;
		float num10;
		UnitDef unitDef;
		float num14;
		for (int k = 1; k <= 4; unitDef = Defs.Units[k], num14 = (float)unitDef.CostGold + 0.5f * (float)unitDef.CostWood + 0.5f * (float)unitDef.CostFood, array2[k] = num10 / Math.Max(1f, num14 / 40f), k++)
		{
			if (flag2)
			{
				num10 = 0f;
				if (num5 > 0)
				{
					num10 += (float)num5 * Defs.Counter((UnitType)k, UnitType.Soldier);
				}
				if (num6 > 0)
				{
					num10 += (float)num6 * Defs.Counter((UnitType)k, UnitType.Archer);
				}
				if (num7 > 0)
				{
					num10 += (float)num7 * Defs.Counter((UnitType)k, UnitType.Spearman);
				}
				if (num8 > 0)
				{
					num10 += (float)num8 * Defs.Counter((UnitType)k, UnitType.Cavalry);
				}
				num10 /= (float)Math.Max(1, num9);
				if (flag)
				{
					float num11 = 0f;
					for (int l = 1; l <= 4; l++)
					{
						num11 += array[l] * Defs.Counter((UnitType)k, (UnitType)l);
					}
					num10 = num10 * 0.7f + num11 * 0.3f;
				}
				continue;
			}
			if (flag)
			{
				num10 = 0f;
				for (int m = 1; m <= 4; m++)
				{
					num10 += array[m] * Defs.Counter((UnitType)k, (UnitType)m);
				}
				continue;
			}
			bool num12;
			if (Stance != 0)
			{
				if (Stance != Posture.Turtle)
				{
					if (k != 1)
					{
						num12 = k == 2;
						goto IL_0309;
					}
				}
				else if (k != 2)
				{
					num12 = k == 3;
					goto IL_0309;
				}
			}
			else if (k != 1)
			{
				num12 = k == 4;
				goto IL_0309;
			}
			goto IL_0312;
			IL_0309:
			if (num12)
			{
				goto IL_0312;
			}
			float num13 = 0.65f;
			goto IL_0317;
			IL_0312:
			num13 = 1f;
			goto IL_0317;
			IL_0317:
			num10 = num13;
		}
		int[] array3 = new int[4] { 1, 2, 3, 4 };
		for (int n = 0; n < array3.Length; n++)
		{
			for (int num15 = n + 1; num15 < array3.Length; num15++)
			{
				if (array2[array3[num15]] > array2[array3[n]])
				{
					int num16 = array3[n];
					array3[n] = array3[num15];
					array3[num15] = num16;
				}
			}
		}
		float[] array4 = new float[3] { 0.5f, 0.3f, 0.2f };
		for (int num17 = 0; num17 < array4.Length; num17++)
		{
			_weight[array3[num17]] = array4[num17];
		}
		_planPrimary = (UnitType)array3[0];
		_planSecondary = (UnitType)array3[1];
	}

	private UnitType ChooseUnit(World w, Situation s)
	{
		int[] array = new int[5] { 0, s.Soldiers, s.Archers, s.Spears, s.Cavalry };
		int num = s.Soldiers + s.Archers + s.Spears + s.Cavalry;
		bool flag = w.Players[(int)Team].Food < 140;
		int num2 = -1;
		float num3 = 0f;
		for (int i = 1; i <= 4; i++)
		{
			if (!(_weight[i] <= 0.001f))
			{
				float num4 = _weight[i] - ((num > 0) ? ((float)array[i] / (float)num) : 0f);
				if (flag && Defs.Units[i].CostFood >= 30)
				{
					num4 *= 0.35f;
				}
				if (num2 < 0 || num4 > num3)
				{
					num2 = i;
					num3 = num4;
				}
			}
		}
		if (num2 < 0)
		{
			num2 = (int)_planPrimary;
		}
		if (!w.CanAfford(Team, (UnitType)num2) || !w.HasPopRoom(Team, (UnitType)num2))
		{
			for (int j = 1; j <= 4; j++)
			{
				if (w.CanAfford(Team, (UnitType)j) && w.HasPopRoom(Team, (UnitType)j))
				{
					return (UnitType)j;
				}
			}
		}
		return (UnitType)num2;
	}

	private string PlanText()
	{
		StringBuilder stringBuilder = new StringBuilder(32);
		for (int i = 1; i <= 4; i++)
		{
			if (!(_weight[i] <= 0.001f))
			{
				if (stringBuilder.Length > 0)
				{
					stringBuilder.Append(" · ");
				}
				stringBuilder.Append(Defs.Unit((UnitType)i).Name).Append(' ').Append((int)Math.Round(_weight[i] * 100f))
					.Append('%');
			}
		}
		if (stringBuilder.Length <= 0)
		{
			return "—";
		}
		return stringBuilder.ToString();
	}

	private UnitType PickUpgradeTarget(World w)
	{
		PlayerState playerState = w.Players[(int)Team];
		UnitType result = UnitType.Peasant;
		int num = 0;
		int num2 = ((playerState.Gold < 450 && !IsSurplusRich(w)) ? 1 : 2);
		for (int i = 1; i < 5; i++)
		{
			if (playerState.UnitLevel[i] < num2)
			{
				int num3 = CountOwn(w, (UnitType)i);
				if (num3 >= UpgradeMinCount && num3 > num)
				{
					num = num3;
					result = (UnitType)i;
				}
			}
		}
		return result;
	}

	private int CountOwn(World w, UnitType type)
	{
		int num = 0;
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.Team == Team && unit.Type == type)
			{
				num++;
			}
		}
		for (int t = 0; t < Defs.Buildings.Length; t++)
		{
			var list = w.BuildingsOf(Team, (BuildingType)t);
			for (int j = 0; j < list.Count; j++)
			{
				Building building = list[j];
				if (!building.Alive)
				{
					continue;
				}
				for (int k = 0; k < building.Queue.Count; k++)
				{
					if (building.Queue[k] == type)
					{
						num++;
					}
				}
			}
		}
		return num;
	}


	private void Expand(World w)
	{
		_expandTimer -= 3f;
		if (_expandTimer > 0f)
		{
			return;
		}
		_expandTimer = 30f;
		if (w.Time < 240f)
		{
			return;
		}
		_ = w.Players[(int)Team];
		Building building = w.NearestCastle(Team, 0f, 0f);
		if (building == null)
		{
			return;
		}
		float num = 0f;
		for (int i = 0; i < w.Nodes.Count; i++)
		{
			ResNode resNode = w.Nodes[i];
			if (resNode.Alive && resNode.Kind == ResType.Gold && !(resNode.DistTo(building) > 25f))
			{
				num += resNode.Amount;
			}
		}
		PlayerState playerState = w.Players[(int)Team];
		Building building2 = NearestFoeCastle(w);
		if (building2 == null)
		{
			return;
		}
		int count;
		ResNode resNode2 = PickBusyFarNode(w, building, building2, out count);
		float num2 = 0f;
		if (resNode2 == null)
		{
			for (int j = 0; j < w.Nodes.Count; j++)
			{
				ResNode resNode3 = w.Nodes[j];
				if (resNode3.Alive && resNode3.Kind == ResType.Gold && !(resNode3.Amount <= 300f) && !(resNode3.DistTo(building) < 20f) && !(resNode3.DistTo(building2) < 14f) && !(resNode3.Amount <= num2))
				{
					num2 = resNode3.Amount;
					resNode2 = resNode3;
				}
			}
		}
		if (resNode2 == null)
		{
			return;
		}
		Building building3 = null;
		var depots = w.BuildingsOf(Team, BuildingType.Warehouse);
		for (int k = 0; k < depots.Count; k++)
		{
			Building building4 = depots[k];
			if (building4.Alive && !(building4.DistTo(resNode2) > 12f))
			{
				building3 = building4;
				break;
			}
		}
		if (building3 == null)
		{
		if (CountDepots(w) >= MaxDepotsFor(w))
			{
				return;
			}
			bool flag = playerState.Gold >= 900 || IsSurplusRich(w);
			bool flag2 = (w.Time > 480f && (float)playerState.Wood >= 160f && w.CountUnits(Team, UnitType.Peasant) >= 14 && CountDepots(w) == 0)
				|| (w.Time >= 420f && IsSurplusRich(w) && CountDepots(w) < 4);
			if (count < 2 && num > 1200f && !flag && !flag2)
			{
				return;
			}
			// 2026-12-25：家门金快见底时，主动派一个人去远矿。以前这一步全靠
			// PickNodeFor 自然把农民挤到远矿；农民路径效率一变，扩张就可能晚很久。
			// 这里只负责把人送过去，仓库仍由下面的正常资源/工人条件决定。
			if (count == 0 && num < 1200f)
			{
				Unit farWorker = PickFreePeasant(w, resNode2);
				if (farWorker != null)
				{
					w.CommandGather(new List<int>(1) { farWorker.Id }, resNode2.Id);
					return;
				}
			}
			// 没有分矿时第一次扩张只需要仓库本身的 60 木；不要因为留 120 木而长期不开矿。
			float num3 = ((num < 500f || CountDepots(w) == 0) ? 60f : 120f);
			if ((float)playerState.Wood < num3)
			{
				return;
			}
			Unit unit = PickFreePeasant(w, resNode2);
			if (unit == null && count > 0)
			{
				unit = PickWorkerAt(w, resNode2);
			}
			if (unit != null)
			{
				w.Map.WorldToCell(resNode2.X + 3f, resNode2.Z + 3f, out var cx, out var cz);
				if (w.Map.NearestPassable(resNode2.X + 3f, resNode2.Z + 3f, out cx, out cz))
				{
					w.CommandBuild(unit.Id, BuildingType.Warehouse, cx, cz);
				}
			}
			return;
		}
		int num4 = 0;
		for (int l = 0; l < w.Units.Count; l++)
		{
			Unit unit2 = w.Units[l];
			if (unit2.Alive && unit2.Team == Team && unit2.Type == UnitType.Peasant && (unit2.State == UnitState.Gathering || unit2.State == UnitState.Returning) && w.GetEntity(unit2.TargetId) is ResNode { Kind: ResType.Gold } resNode4 && resNode4.DistTo(building3) <= 12f)
			{
				num4++;
			}
		}
		if (num4 >= 2)
		{
			return;
		}
		for (int m = 0; m < 2 - num4; m++)
		{
			Unit unit3 = PickFreePeasant(w, resNode2);
			if (unit3 == null)
			{
				break;
			}
			w.CommandGather(new List<int>(1) { unit3.Id }, resNode2.Id);
		}
	}

	private Unit PickWorkerAt(World w, ResNode n)
	{
		Unit result = null;
		float num = float.MaxValue;
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.Team == Team && unit.Type == UnitType.Peasant && (unit.State == UnitState.Gathering || unit.State == UnitState.Returning) && w.GetEntity(unit.TargetId) is ResNode { Alive: not false } resNode && !(resNode.DistTo(n) > 12f))
			{
				float num2 = unit.DistTo(n);
				if (!(num2 >= num))
				{
					num = num2;
					result = unit;
				}
			}
		}
		return result;
	}

	private ResNode PickBusyFarNode(World w, Building castle, Building foeCastle, out int count)
	{
		count = 0;
		ResNode result = null;
		int num = 0;
		int num2 = 0;
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.Team == Team && unit.Type == UnitType.Peasant && (unit.State == UnitState.Gathering || unit.State == UnitState.Returning) && w.GetEntity(unit.TargetId) is ResNode { Alive: not false } resNode && !(resNode.DistTo(castle) <= 22f) && !(resNode.DistTo(foeCastle) < 14f) && !DepotNear(w, resNode))
			{
				int num3 = CountGatherersNear(w, resNode);
				num2 += num3;
				if (num3 > num)
				{
					num = num3;
					result = resNode;
				}
			}
		}
		count = num2;
		if (num2 < 2)
		{
			return null;
		}
		return result;
	}

	private int CountDepots(World w)
	{
		return w.CountBuildings(Team, BuildingType.Warehouse);
	}

	/// <summary>2026-12-23 G：资源过剩的大图允许更多分矿仓库。</summary>
	private int MaxDepotsFor(World w)
	{
		return IsSurplusRich(w) ? 6 : 3;
	}

	private bool DepotNear(World w, ResNode n)
	{
		var list = w.BuildingsOf(Team, BuildingType.Warehouse);
		for (int i = 0; i < list.Count; i++)
		{
			Building building = list[i];
			if (building.Alive && building.Complete && building.DistTo(n) <= 12f)
			{
				return true;
			}
		}
		return false;
	}

	private int CountGatherersNear(World w, ResNode n)
	{
		int num = 0;
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.Team == Team && unit.Type == UnitType.Peasant && (unit.State == UnitState.Gathering || unit.State == UnitState.Returning) && w.GetEntity(unit.TargetId) is ResNode { Alive: not false } resNode && resNode.DistTo(n) <= 12f)
			{
				num++;
			}
		}
		return num;
	}

	private Unit PickFreePeasant(World w, ResNode target)
	{
		Unit result = null;
		float num = float.MaxValue;
		int num2 = int.MaxValue;
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (!unit.Alive || unit.Team != Team || unit.Type != 0 || unit.State == UnitState.Building || unit.State == UnitState.Moving)
			{
				continue;
			}
			int num3 = ((unit.State != 0) ? ((!(w.GetEntity(unit.TargetId) is ResNode { Kind: ResType.Gold } resNode)) ? 4 : ((resNode.Amount < 200f) ? 1 : ((resNode.Gatherers < 3) ? 3 : 2))) : 0);
			if (num3 <= num2)
			{
				float num4 = unit.DistTo(target);
				if (num3 != num2 || !(num4 >= num))
				{
					num2 = num3;
					num = num4;
					result = unit;
				}
			}
		}
		if (num2 < 4)
		{
			return result;
		}
		return null;
	}

	private void Harass(World w, Situation s)
	{
		// 2026-12-22 D：骚扰队独立于主力；每拍清掉已死亡/已归队的旧成员。
		if (_harassSquad.Count > 0)
		{
			var stale = new List<int>();
			foreach (int id in _harassSquad)
			{
				var u = w.GetEntity(id) as Unit;
				if (u == null || !u.Alive || u.IsMilitary == false) stale.Add(id);
			}
			for (int si = 0; si < stale.Count; si++) _harassSquad.Remove(stale[si]);
		}
		// 2026-12-22 D：骚扰队已出去超过 35 秒且人数少于 2，主动撤回，避免零星送兵。
		if (_harassSquad.Count > 0 && w.Time >= _harassRetreatAt)
		{
			_harassRetreatAt = w.Time + 35f;
			if (_harassSquad.Count < 2)
			{
				List<int> retreat = new List<int>();
				foreach (int id in _harassSquad)
				{
					var u = w.GetEntity(id) as Unit;
					if (u != null && u.Alive && u.Team == Team && u.IsMilitary) retreat.Add(id);
				}
				if (retreat.Count > 0)
				{
					Building h = w.NearestCastle(Team, 0f, 0f);
					if (h != null) w.CommandMove(retreat, h.X, h.Z);
				}
				_harassSquad.Clear();
			}
		}
		_harassTimer -= ThinkStep();
		if (_harassTimer > 0f)
		{
			return;
		}
		_harassTimer = 20f;
		if (!AllowHarass)
		{
			return;
		}
		int num = Math.Max(3, MinArmyToPush / 2);
		if (s.AliveMilitary < MinArmyToPush + num)
		{
			return;
		}
		Building building = NearestFoeCastle(w);
		if (building == null || _pushing)
		{
			return;
		}
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.IsMilitary && w.IsFoe(Team, unit.Team) && w.IsVisibleTo(Team, unit.X, unit.Z) && unit.DistTo(building) < 25f)
			{
				return;
			}
		}
		ResNode resNode = null;
		float num2 = float.MaxValue;
		if (_intel.HasEnemyNode && _intel.LastEnemyNodeTime > 0f && w.Time - _intel.LastEnemyNodeTime < 240f)
		{
			for (int j = 0; j < w.Nodes.Count; j++)
			{
				ResNode resNode2 = w.Nodes[j];
				if (resNode2.Alive && !(resNode2.Amount <= 0f) && !(Math.Abs(resNode2.X - _intel.LastEnemyNodeX) > 2f) && !(Math.Abs(resNode2.Z - _intel.LastEnemyNodeZ) > 2f))
				{
					resNode = resNode2;
					break;
				}
			}
		}
		for (int k = 0; k < w.Nodes.Count; k++)
		{
			ResNode resNode3 = w.Nodes[k];
			if (resNode3.Alive && resNode3.Kind == ResType.Gold && !(resNode3.Amount <= 0f))
			{
				float num3 = resNode3.DistTo(building);
				if (resNode == null && num3 < num2)
				{
					num2 = num3;
					resNode = resNode3;
				}
			}
		}
		if (resNode == null)
		{
			return;
		}
		_harassIds.Clear();
		_harassSquad.Clear();
		for (int l = 0; l < 3; l++)
		{
			Unit unit2 = null;
			float num4 = -1f;
			for (int m = 0; m < w.Units.Count; m++)
			{
				Unit unit3 = w.Units[m];
				if (unit3.Alive && unit3.Team == Team && unit3.IsMilitary && !IsScout(unit3)
					&& !IsHomeGuard(w, unit3) && !_sentHome.Contains(unit3.Id)
					&& !_harassIds.Contains(unit3.Id) && !(unit3.Def.Speed <= num4))
				{
					num4 = unit3.Def.Speed;
					unit2 = unit3;
				}
			}
			if (unit2 == null)
			{
				break;
			}
			_harassIds.Add(unit2.Id);
		}
		if (_harassIds.Count != 0)
		{
			for (int h = 0; h < _harassIds.Count; h++) _harassSquad.Add(_harassIds[h]);
			_harassRetreatAt = w.Time + 35f;
			w.CommandAttackMove(_harassIds, resNode.X, resNode.Z);
			HarassCount++;
		}
	}

	private void PullWoundedHome(World w, Situation s)
	{
		Building building = w.NearestCastle(Team, 0f, 0f);
		if (building == null)
		{
			return;
		}
		PlayerState p = w.Players[(int)Team];
		if (s.MyStrength >= s.EnemyArmyStrength * 1.05f)
		{
			return;
		}
		_woundedIds.Clear();
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.Team == Team && unit.IsMilitary && !IsScout(unit) && !IsHomeGuard(w, unit))
			{
				if (unit.Hp > unit.MaxHp * _woundThreshold)
				{
					_sentHome.Remove(unit.Id);
				}
				else if (!_sentHome.Contains(unit.Id) && unit.State != 0 && !(unit.DistTo(building) < 6f) && (SimTuning.HealMode != 2 || CanPayHeal(p, unit)))
				{
					_sentHome.Add(unit.Id);
					_woundedIds.Add(unit.Id);
				}
			}
		}
		if (_woundedIds.Count > 0)
		{
			w.CommandMove(_woundedIds, building.X, building.Z);
		}
	}

	/// <summary>
	/// 这个单位是否仍在“撤回主城”里。血线恢复后顺手把过期的 _sentHome 清掉，
	/// 这样 AI 的下一波攻击/增援能把它重新带上，不会只因为 id 还在集合里就永久落下。
	/// </summary>
	private bool IsRetreating(Unit u)
	{
		if (u == null || !_sentHome.Contains(u.Id)) return false;
		if (u.Hp > u.MaxHp * _woundThreshold)
		{
			_sentHome.Remove(u.Id);
			return false;
		}
		return true;
	}

	private bool CanPayHeal(PlayerState p, Unit u)
	{
		float num = (1f - u.Hp / Math.Max(1f, u.MaxHp)) * SimTuning.HealCostScale;
		if ((float)u.Def.CostGold * num <= (float)p.Gold - 60f && (float)u.Def.CostFood * num <= (float)p.Food - 60f)
		{
			return (float)u.Def.CostWood * num <= (float)p.Wood - 40f;
		}
		return false;
	}

	private bool IsScout(Unit u)
	{
		if (u != null && _scoutUnitId >= 0)
		{
			return u.Id == _scoutUnitId;
		}
		return false;
	}

	private void GatherIdle(World w, Situation s)
	{
		List<int> list = new List<int>();
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.Team == Team && unit.IsMilitary && !IsScout(unit) && unit.State == UnitState.Idle && !(unit.DistTo(s.RallyX, s.RallyZ) < 3f))
			{
				list.Add(unit.Id);
			}
		}
		if (list.Count > 0)
		{
			w.CommandMove(list, s.RallyX, s.RallyZ);
		}
	}

	private void AttackMoveArmy(World w, float x, float z)
	{
		_armyIds.Clear();
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.Team == Team && unit.IsMilitary && !IsScout(unit)
				&& !_harassSquad.Contains(unit.Id) && !IsHomeGuard(w, unit) && !IsRetreating(unit))
			{
				_armyIds.Add(unit.Id);
			}
		}
		if (_armyIds.Count > 0)
		{
			w.CommandAttackMove(_armyIds, x, z);
		}
	}

	private bool IsHomeGuard(World w, Unit u)
	{
		CallsIsHomeGuard++;
		if (u == null) return false;
		if (_harassSquad.Contains(u.Id)) return false;
		// 推兵期只有已认定守家的兵可能是守家；其余无论主城远近都返回 false，
		// 所以先按 id 早退，省掉每个兵的主城查询和距离计算。
		if (_pushing && !_homeGuardIds.Contains(u.Id)) return false;
		Building home = w.NearestCastle(Team, 0f, 0f);
		if (home == null || u.DistTo(home) > 20f) return false;
		if (_homeGuardIds.Contains(u.Id))
		{
			// 守家兵的位置可能暂时离开主城（追击/撤退），仍保留身份，避免主攻队和守家队来回抢人。
			return true;
		}
		int total = 0;
		for (int i = 0; i < w.Units.Count; i++)
			if (w.Units[i].Alive && w.Units[i].Team == Team && w.Units[i].IsMilitary) total++;
		int want = Math.Min(3, Math.Max(1, total / 4));
		// 主攻已经出发后，只再补一次守家名额；不要每次刷新都把新兵从主攻队里抢走。
		if (_homeGuardIds.Count < want)
		{
			_homeGuardIds.Add(u.Id);
			return true;
		}
		return false;
	}

	private void ReinforceFront(World w, float tx, float tz)
	{
		if (!_pushing || w == null)
		{
			_reinforcedIds.Clear();
		}
		else
		{
			// 前线主力已经伤亡过半时不再持续送新兵；等主攻撤退/重整后再补。
			int home = 0;
			for (int i = 0; i < w.Units.Count; i++)
			{
				var q = w.Units[i];
				if (q.Alive && q.Team == Team && q.IsMilitary && !IsScout(q)
					&& !_harassSquad.Contains(q.Id) && !IsHomeGuard(w, q)) home++;
			}
			if (home < Math.Max(2, MinArmyToPush / 2))
			{
				_reinforcedIds.Clear();
				return;
			}
			if (NearestFoeCastle(w) == null)
			{
				return;
			}
			Building building = w.NearestCastle(Team, 0f, 0f);
			if (building == null)
			{
				return;
			}
			_reinforceReissue -= ThinkStep();
			if (_reinforceReissue <= 0f)
			{
				_reinforceReissue = 5f;
				_reinforcedIds.Clear();
			}
			_armyIds.Clear();
			for (int i = 0; i < w.Units.Count; i++)
			{
				Unit unit = w.Units[i];
				if (unit.Alive && unit.Team == Team && unit.IsMilitary && !IsScout(unit)
					&& !_harassSquad.Contains(unit.Id) && !IsHomeGuard(w, unit)
					&& !IsRetreating(unit)
					&& !(unit.DistTo(building) > 35f) && _reinforcedIds.Add(unit.Id))
				{
					_armyIds.Add(unit.Id);
				}
			}
			if (_armyIds.Count != 0)
			{
				w.CommandAttackMove(_armyIds, tx, tz);
			}
		}
	}

		private Building PickAttackTarget(World w, Situation s)
		{
			Building building = NearestFoeCastle(w);
			// 2026-12-29：6v6v6 里单个玩家的主城被毁后，它的农场/兵营还活着；AI 之前会
			// 把这些“没有主城的队伍”的建筑当主攻目标，整支军队一直往旧基地跑。
			// 只要敌方还有主城，目标就只从仍有主城的队伍里选；这样失城一方的剩余建筑
			// 不再抢走主攻，AI 会转向剩下的敌方主城/有主城的队伍。
			bool anyFoeCastle = building != null;
			Team team = PrimaryFoe(w);
		bool flag = s.EnemyArmyStrength < Math.Max(40f, s.MyStrength * 0.25f);
		Building building2 = null;
		float num = 0f;
		int currentId = _raidTargetId;
		float currentScore = 0f;
		for (int i = 0; i < w.Buildings.Count; i++)
		{
				Building building3 = w.Buildings[i];
				if (building3.Alive && building3.Complete && w.IsFoe(Team, building3.Team) && w.IsExploredTo(Team, building3.X, building3.Z))
				{
					if (anyFoeCastle && w.NearestCastle(building3.Team, 0f, 0f) == null) continue;
					float num2 = building3.Type switch
				{
					BuildingType.Barracks => 3.2f, 
					BuildingType.Warehouse => 2.6f, 
					BuildingType.Farm => 2.4f, 
					BuildingType.House => 1.4f, 
					BuildingType.Tower => 1f, 
					BuildingType.Wall => 0.35f, 
					BuildingType.Watchtower => 0.8f, 
					BuildingType.Castle => flag ? 9f : 2.2f, 
					_ => 0.8f, 
				} * 120f / (building3.Hp + 120f);
				// 2026-12-23 G：优先拆敌方仓库/农场（经济建筑），并把低血量目标作为次要收益。
				if (building3.Type == BuildingType.Warehouse || building3.Type == BuildingType.Farm)
					num2 *= 1.12f;
				else if (building3.Type == BuildingType.Watchtower)
					num2 *= 0.9f;
				// 瞭望塔本身没有攻击；若敌方已经有多个瞭望塔，继续优先拆价值有限，
				// 只在离基地很近或当前没有其他目标时考虑。
				// 多敌人对局：按建筑所属阵营查询塔覆盖，不能只看 PrimaryFoe。
				int num3 = EnemyTowersAt(building3.Team, building3.X, building3.Z, w);
				if (num3 > 0 && !TowerContested(team, building3.X, building3.Z, w))
				{
					num2 *= Math.Max(0.3f, 1f - 0.18f * (float)num3);
				}
				if (building != null)
				{
					float num4 = building3.DistTo(building);
					num2 *= 1f - Math.Min(0.3f, num4 / 300f);
				}
				if (building3.Id == currentId) currentScore = num2;
				if (num2 > num)
				{
					num = num2;
					building2 = building3;
				}
			}
		}
		// 2026-12-24 左右来回换目标：给主攻方向加迟滞和最短锁定。
		// 旧目标还活着且看得见时：
		//   - 锁定时间内不换方向；
		//   - 新目标评分必须比旧目标高 25% 以上才换。
		// 旧目标被拆/丢失后立刻换，不拖。
			Building current = currentId >= 0 ? w.GetEntity(currentId) as Building : null;
			bool currentValid = current != null && current.Alive && current.Complete
				&& w.IsFoe(Team, current.Team) && w.IsExploredTo(Team, current.X, current.Z)
				&& (!anyFoeCastle || w.NearestCastle(current.Team, 0f, 0f) != null);
		if (currentValid && currentScore > 0f)
		{
			if (building2 == null || building2.Id == currentId)
			{
				_raidTargetId = currentId;
				return current;
			}
			if (w.Time < _raidLockUntil || num < currentScore * RaidSwitchMargin)
			{
				_raidTargetId = currentId;
				return current;
			}
			_raidTargetId = building2.Id;
			_raidLockUntil = w.Time + RaidTargetLockSeconds;
			return building2;
		}
		if (building2 == null)
		{
			_raidTargetId = building != null ? building.Id : -1;
			if (building != null) _raidLockUntil = w.Time + RaidTargetLockSeconds;
			return building;
		}
		_raidTargetId = building2.Id;
		_raidLockUntil = w.Time + RaidTargetLockSeconds;
		return building2;
	}

	private bool TowerCovering(Team team, float x, float z, World w)
	{
		float num = Defs.Building(BuildingType.Tower).Range + 1.5f;
		var towers = w.BuildingsOf(team, BuildingType.Tower);
		for (int i = 0; i < towers.Count; i++)
		{
			Building building = towers[i];
			if (building.Alive && building.Complete && w.IsExploredTo(Team, building.X, building.Z) && building.DistTo(x, z) <= num)
			{
				return true;
			}
		}
		return false;
	}

	private int EnemyTowersAt(Team team, float x, float z, World w)
	{
		int num = 0;
		float num2 = Defs.Building(BuildingType.Tower).Range + 1.5f;
		var towers = w.BuildingsOf(team, BuildingType.Tower);
		for (int i = 0; i < towers.Count; i++)
		{
			Building building = towers[i];
			if (building.Alive && building.Complete && building.DistTo(x, z) <= num2)
			{
				num++;
			}
		}
		return num;
	}

	private bool TowerContested(Team team, float x, float z, World w)
	{
		float num = Defs.Building(BuildingType.Tower).Range + 1.5f;
		var towers = w.BuildingsOf(team, BuildingType.Tower);
		for (int i = 0; i < towers.Count; i++)
		{
			Building building = towers[i];
			if (!building.Alive || !building.Complete || building.DistTo(x, z) > num)
			{
				continue;
			}
			for (int j = 0; j < w.Units.Count; j++)
			{
				Unit unit = w.Units[j];
				if (unit.Alive && unit.IsMilitary && w.IsFoe(team, unit.Team) && unit.DistTo(building) <= 3.5f)
				{
					return true;
				}
			}
		}
		return false;
	}

	private void FocusFireTick(World w)
	{
		// 2026-12-23 E：集火目标不应跨敌队乱切；保留稳定目标，减少混战路径抖动。
		_focusTimer -= ThinkStep();
		if (_focusTimer > 0f)
		{
			return;
		}
		_focusTimer = 4f;
		float num = 0f;
		float num2 = 0f;
		int num3 = 0;
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.Team == Team && unit.IsMilitary && !IsScout(unit))
			{
				num += unit.X;
				num2 += unit.Z;
				num3++;
			}
		}
		if (num3 == 0)
		{
			return;
		}
		num /= (float)num3;
		num2 /= (float)num3;
		Unit unit2 = PickFocusTarget(w, num, num2, 20f, out float bestScore, out float currentScore);
		// 2026-12-24：集火目标加迟滞/锁定，避免 4 秒一次地在左右两侧的敌人之间来回点名。
		Unit current = _focusTargetId >= 0 ? w.GetEntity(_focusTargetId) as Unit : null;
		if (current != null && current.Alive && currentScore > 0f
			&& unit2 != null && unit2.Id != current.Id)
		{
			if (w.Time < _focusLockUntil || bestScore < currentScore * FocusSwitchMargin)
			{
				return;
			}
		}
		if (unit2 == null)
		{
			_focusTargetId = -1;
		}
		else
		{
			if (unit2.Id == _focusTargetId)
			{
				return;
			}
			// 同一时间段内按目标所属阵营轮换，避免多个敌人时远程火力只堆在前军。
			_focusTargetId = unit2.Id;
			_focusLockUntil = w.Time + FocusTargetLockSeconds;
			_armyIds.Clear();
			float num4 = 784f;
			for (int j = 0; j < w.Units.Count; j++)
			{
				Unit unit3 = w.Units[j];
				if (unit3.Alive && unit3.Team == Team && unit3.IsMilitary && !IsScout(unit3) && !(unit3.Def.Range <= 2f))
				{
					float num5 = unit3.X - num;
					float num6 = unit3.Z - num2;
					if (!(num5 * num5 + num6 * num6 > num4)
						&& !(unit3.DistTo(unit2) > unit3.Def.Range + 3f)
						&& !TowerCovering(unit2.Team, unit3.X, unit3.Z, w))
					{
						_armyIds.Add(unit3.Id);
					}
				}
			}
			if (_armyIds.Count > 0)
			{
				w.CommandAttack(_armyIds, unit2.Id);
			}
		}
	}

	private Unit PickFocusTarget(World w, float cx, float cz, float radius, out float bestScore, out float currentScore)
	{
		CallsPickFocusTarget++;
		Unit result = null;
		float num = 0f;
		float current = 0f;
        float num2 = radius * radius;
		// 集火决策由远程单位执行，取本队第一个在役远程兵作为 viewer；只有远程兵种
		// （目前是弓兵）的克制关系和“它是否在打我”进入评分，和风筝共用 ThreatScore。
		Unit focusViewer = null;
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit own = w.Units[i];
			if (own.Alive && own.Team == Team && own.IsMilitary && !IsScout(own) && own.Def.Range > 2f)
			{
				focusViewer = own;
				break;
			}
		}
		// 2026-12-25：原来每个候选敌人都会扫一遍全部单位统计“已有多少远程集火”，
		// 在万兵规模是 O(N²)。目标分配在一次 PickFocusTarget 内不会变，先扫一遍建表即可。
		_focusAssigned.Clear();
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit own = w.Units[i];
			if (!own.Alive || own.Team != Team || !own.IsMilitary || IsScout(own)
				|| own.Def.Range <= 2f || own.TargetId < 0)
				continue;
			int count;
			_focusAssigned.TryGetValue(own.TargetId, out count);
			_focusAssigned[own.TargetId] = count + 1;
		}
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (!unit.Alive || !w.IsFoe(Team, unit.Team) || !w.IsVisibleTo(Team, unit.X, unit.Z))
			{
				continue;
			}
			float num3 = unit.X - cx;
			float num4 = unit.Z - cz;
			float num5 = num3 * num3 + num4 * num4;
			if (!(num5 > num2))
			{
				// 2026-12-23 E：借鉴 Petra 的反堆叠评分；已有多名远程单位集火的目标降权，
				// 避免全队把所有火力压在一个已经必死的目标上。
				int assigned = 0;
				_focusAssigned.TryGetValue(unit.Id, out assigned);
				float dogpile = assigned >= 6 ? 0.35f : (assigned >= 4 ? 0.6f : (assigned >= 3 ? 0.8f : 1f));
				UnitDef def = unit.Def;
				float num6 = (float)def.CostGold + (float)def.CostFood * 0.5f + (float)def.CostWood * 0.5f;
				if (num6 < 1f)
				{
					num6 = 20f;
				}
				float num7 = num6 / (unit.Hp + 10f);
				if (unit.Type == UnitType.Peasant)
				{
					num7 *= 1.4f;
				}
				if (def.Range > 2f)
				{
					num7 *= 1.3f;
				}
				// 与风筝逃向/临时开火共用同一份兵种威胁权重；映射到集火评分的温和倍率
				// （骑兵1.2、弓兵1.1、长枪1.05、步兵1.0、农民0.85），仍保留价值/血量/距离/反堆叠。
				num7 *= 0.8f + 0.1f * World.ThreatWeight(unit);
				if (focusViewer != null)
				{
					float baseThreat = World.ThreatWeight(unit) * 10f;
					if (baseThreat > 0.01f)
					{
						num7 *= w.ThreatScore(focusViewer, unit, 0f) / baseThreat;
					}
				}
				num7 *= dogpile;
				num7 *= 1f - 0.25f * (float)Math.Sqrt(num5) / radius;
				if (unit.Id == _focusTargetId) current = num7;
				if (num7 > num)
				{
					num = num7;
					result = unit;
				}
			}
		}
		bestScore = num;
		currentScore = current;
		return result;
	}

	private void MoveArmy(World w, float x, float z)
	{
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
		if (list.Count > 0)
		{
			// 2026-12-23 E：撤退/集结点命令明确清掉远程的攻击移动状态，避免边撤边回头追人。
			w.CommandMove(list, x, z);
		}
	}

	public void SetOpeningSteps(IList<OpeningStep> steps, float until = 240f)
	{
		Opening.Clear();
		for (int i = 0; i < steps.Count; i++)
		{
			Opening.Add(steps[i]);
		}
		_openingIndex = 0;
		_openingBlocked = 0f;
		OpeningFinishedAt = -1f;
		OpeningUntil = until;
	}

	public void SetOpening(OpeningSpec spec)
	{
		Spec = spec;
		Opening.Clear();
		_openingIndex = 0;
		_openingBlocked = 0f;
		OpeningFinishedAt = -1f;
		Opening.Add(new OpeningStep
		{
			At = 0f,
			Kind = OpeningKind.Peasant,
			Count = spec.Peasants
		});
		Opening.Add(new OpeningStep
		{
			At = spec.BarracksAt,
			Kind = OpeningKind.Barracks,
			Count = 1
		});
		Opening.Add(new OpeningStep
		{
			At = spec.BarracksAt,
			Kind = OpeningKind.Farm,
			Count = spec.Farms
		});
		Opening.Add(new OpeningStep
		{
			At = spec.BarracksAt,
			Kind = OpeningKind.Soldier,
			Count = spec.Soldiers
		});
		Opening.Add(new OpeningStep
		{
			At = spec.BarracksAt + 45f,
			Kind = OpeningKind.Peasant,
			Count = spec.Peasants2
		});
	}

	public bool OpeningActive(World w)
	{
		if (UseOpening && w != null && w.Time < OpeningUntil)
		{
			return _openingIndex < Opening.Count;
		}
		return false;
	}

	/// <summary>
	/// 2026-12-22：如果侦察兵在开局窗口里发现对面明显加速（没兵营就来了多兵）或
	/// 明显龟缩（较晚才见到兵营/兵），把当前开局表切换到对应战术分支。
	/// 只改尚未走完的序列，不重置已完成的步骤；每个分支只触发一次。
	/// </summary>
	private void AdaptOpeningStrategy(World w, Situation s)
	{
		if (!UseOpening || w == null || _openingStrategy != 0) return;
		if (w.Time < 35f || w.Time > 130f || _intel.Total <= 0 || !_intel.IsFresh(w.Time, 60f)) return;
		int known = _intel.Total;
		// 只使用侦察记忆，不扫描全图真实建筑。
		int enemyBarracks = _intel.EnemyBarracks;
		bool buildingsSeen = enemyBarracks > 0 || _intel.EnemyFarms > 0 || _intel.EnemyHouses > 0
		                     || _intel.EnemyWarehouses > 0 || _intel.EnemyTowers > 0 || _intel.SawEnemyCastle;
		bool buildingsFresh = _intel.LastEnemyBuildingSeenTime > 0f
			&& w.Time - _intel.LastEnemyBuildingSeenTime <= 120f;
		if (known >= 3 && buildingsSeen && buildingsFresh && enemyBarracks == 0)
		{
			_openingStrategy = 1;
			_enemyEarlyRushSeen = true;
			// 快攻分支：缩短兵营门槛、先补一队兵再补农。
			OpeningSpec rush = default(OpeningSpec);
			rush.Peasants = 7;
			rush.BarracksAt = 25f;
			rush.Farms = 2;
			rush.Soldiers = 6;
			rush.Peasants2 = 12;
			SetOpening(rush);
			OpeningUntil = Math.Max(OpeningUntil, 210f);
			return;
		}
		if (known >= 4 && buildingsFresh && enemyBarracks > 0 && w.Time >= 100f)
		{
			_openingStrategy = 2;
			_enemyTurtleSeen = true;
			// 龟缩分支：优先经济/农民，晚一点出兵，避免把兵送进塔。
			OpeningSpec turtle = default(OpeningSpec);
			turtle.Peasants = 12;
			turtle.BarracksAt = 75f;
			turtle.Farms = 3;
			turtle.Soldiers = 4;
			turtle.Peasants2 = 18;
			SetOpening(turtle);
			OpeningUntil = Math.Max(OpeningUntil, 240f);
		}
	}

	private bool StepOpening(World w, Situation s)
	{
		PlayerState playerState = w.Players[(int)Team];
		if (playerState.Pop >= playerState.PopCap - 1 && s.Houses < MaxHousesFor(w) && playerState.Wood >= 50 && TryBuild(w, BuildingType.House))
		{
			return true;
		}
		int num = 0;
		while (_openingIndex < Opening.Count && num++ < 8)
		{
			OpeningStep step = Opening[_openingIndex];
			if (w.Time < step.At)
			{
				return false;
			}
			if (OpeningDone(s, step))
			{
				_openingIndex++;
				_openingBlocked = 0f;
				continue;
			}
			if (OpeningDo(w, s, step))
			{
				_openingBlocked = 0f;
				return true;
			}
			if (OpeningPrereqMissing(w, s, step))
			{
				return false;
			}
			_openingBlocked += ThinkStep();
			if (_openingBlocked < 15f)
			{
				return false;
			}
			_openingIndex++;
			_openingBlocked = 0f;
		}
		if (_openingIndex >= Opening.Count && OpeningFinishedAt < 0f)
		{
			OpeningFinishedAt = w.Time;
		}
		return false;
	}

	private bool OpeningDone(Situation s, OpeningStep step)
	{
		return step.Kind switch
		{
			OpeningKind.Peasant => s.Peasants >= step.Count, 
			OpeningKind.House => s.Houses >= step.Count, 
			OpeningKind.Farm => s.Farms >= step.Count, 
			OpeningKind.Barracks => s.Barracks >= step.Count, 
			OpeningKind.Tower => s.Towers >= step.Count, 
			OpeningKind.Soldier => s.Soldiers >= step.Count, 
			OpeningKind.Archer => s.Archers >= step.Count, 
			OpeningKind.Spearman => s.Spears >= step.Count, 
			OpeningKind.Cavalry => s.Cavalry >= step.Count, 
			_ => true, 
		};
	}

	private bool OpeningDo(World w, Situation s, OpeningStep step)
	{
		switch (step.Kind)
		{
		case OpeningKind.Peasant:
			if (w.CanAfford(Team, UnitType.Peasant) && w.HasPopRoom(Team, UnitType.Peasant) && s.Castle != null && s.Castle.Team == Team)
			{
				return w.CommandTrain(s.Castle.Id, UnitType.Peasant);
			}
			return false;
		case OpeningKind.House:
			return TryBuild(w, BuildingType.House);
		case OpeningKind.Farm:
			return TryBuild(w, BuildingType.Farm);
		case OpeningKind.Barracks:
			return TryBuild(w, BuildingType.Barracks);
		case OpeningKind.Tower:
			return TryBuild(w, BuildingType.Tower);
		default:
		{
			UnitType type = UnitOf(step.Kind);
			if (!w.CanAfford(Team, type) || !w.HasPopRoom(Team, type))
			{
				return false;
			}
			Building building = ShortestBarracks(w);
			if (building != null)
			{
				return w.CommandTrain(building.Id, type);
			}
			return false;
		}
		}
	}

	private bool OpeningPrereqMissing(World w, Situation s, OpeningStep step)
	{
		switch (step.Kind)
		{
		case OpeningKind.Peasant:
			if (s.Castle != null && s.Castle.Team == Team)
			{
				return s.Castle.Queue.Count >= Defs.QueueCapacity;
			}
			return true;
		case OpeningKind.House:
		case OpeningKind.Farm:
		case OpeningKind.Barracks:
		case OpeningKind.Tower:
			return PickBuilder(w, (s.Castle != null) ? s.Castle.X : 0f, (s.Castle != null) ? s.Castle.Z : 0f) == null;
		default:
			return ShortestBarracks(w) == null;
		}
	}

	private static UnitType UnitOf(OpeningKind k)
	{
		return k switch
		{
			OpeningKind.Archer => UnitType.Archer, 
			OpeningKind.Spearman => UnitType.Spearman, 
			OpeningKind.Cavalry => UnitType.Cavalry, 
			_ => UnitType.Soldier, 
		};
	}

	private Building ShortestBarracks(World w)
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
		return building;
	}

	private void UpdateOutlook(World w)
	{
		for (int i = 0; i < 3; i++)
		{
			_outlook[i] = default(KindOutlook);
		}
		for (int j = 0; j < w.Nodes.Count; j++)
		{
			ResNode resNode = w.Nodes[j];
			if (resNode.Alive && !(resNode.Amount <= 0f))
			{
				int kind = (int)resNode.Kind;
				KindOutlook kindOutlook = _outlook[kind];
				kindOutlook.Points++;
				kindOutlook.Amount += resNode.Amount;
				kindOutlook.Gatherers += resNode.Gatherers;
				int num = ((resNode.Gatherers > 3) ? 3 : resNode.Gatherers);
				kindOutlook.NetPerSec += (float)num * Defs.GatherRateFor(resNode.Kind) * w.GatherBonus(Team, resNode.X, resNode.Z) - Defs.NodeRegenPerSecond;
				_outlook[kind] = kindOutlook;
			}
		}
		for (int k = 0; k < 3; k++)
		{
			KindOutlook kindOutlook2 = _outlook[k];
			kindOutlook2.SecondsLeft = ((kindOutlook2.NetPerSec > 0.01f) ? (kindOutlook2.Amount / kindOutlook2.NetPerSec) : float.MaxValue);
			if (kindOutlook2.Points == 0)
			{
				kindOutlook2.SecondsLeft = 0f;
			}
			_outlook[k] = kindOutlook2;
		}
	}

	public float SecondsUntilEmpty(ResType kind)
	{
		return _outlook[(int)kind].SecondsLeft;
	}

	public int NodePointsOf(ResType kind)
	{
		return _outlook[(int)kind].Points;
	}

	private ResNode PickNodeFor(World w, ResType kind, float x, float z)
	{
		Building building = NearestFoeCastle(w);
		ResNode resNode = null;
		float num = float.MaxValue;
		for (int i = 0; i < w.Nodes.Count; i++)
		{
			ResNode resNode2 = w.Nodes[i];
			if (resNode2.Alive && !(resNode2.Amount <= 0f) && resNode2.Kind == kind && (building == null || !(resNode2.DistTo(building) < 14f)))
			{
				float num2 = resNode2.DistTo(x, z);
				num2 = ((resNode2.Gatherers < 3) ? (num2 + (float)resNode2.Gatherers * 3f) : (num2 + 25f));
				if (num2 < num)
				{
					num = num2;
					resNode = resNode2;
				}
			}
		}
		if (resNode == null && building != null)
		{
			for (int j = 0; j < w.Nodes.Count; j++)
			{
				ResNode resNode3 = w.Nodes[j];
				if (resNode3.Alive && !(resNode3.Amount <= 0f) && resNode3.Kind == kind)
				{
					float num3 = resNode3.DistTo(x, z) + ((resNode3.Gatherers >= 3) ? 25f : ((float)resNode3.Gatherers * 3f));
					if (num3 < num)
					{
						num = num3;
						resNode = resNode3;
					}
				}
			}
		}
		return resNode;
	}

	private float RiskFactor(ResType kind, int bank)
	{
		KindOutlook kindOutlook = _outlook[(int)kind];
		if (kindOutlook.Points == 0)
		{
			return 0f;
		}
		if (kindOutlook.SecondsLeft > 60f)
		{
			return 1f;
		}
		if (bank < 120)
		{
			return 1f;
		}
		return 0.25f;
	}

	private int WoodGoal(World w)
	{
		if (w.CountBuildings(Team, BuildingType.House) >= HouseTargetFor(w) && w.CountBuildings(Team, BuildingType.Barracks) >= 2 && w.CountBuildings(Team, BuildingType.Farm) >= FarmTargetFor(w))
		{
			return 200;
		}
		return 320;
	}

	private void RebalanceGatherers(World w)
	{
		if (w.GameOver)
		{
			return;
		}
		PlayerState p = w.Players[(int)Team];
		UpdateOutlook(w);
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		// Rebalance 原来在 3 秒一次的节拍里最多扫全图单位 9 次（计数、近敌城重派、空闲补派，
		// 以及 FindGatherer 的候选搜索）。这里先一次性取出本方农民，后面都复用这份快照；
		// 本方法只发指令，不会新增/移除单位，所以快照后的状态检查仍等价。
		_ownPeasants.Clear();
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.Team == Team && unit.Type == UnitType.Peasant)
				_ownPeasants.Add(unit);
		}
		for (int i = 0; i < _ownPeasants.Count; i++)
		{
			Unit unit = _ownPeasants[i];
			if (unit.State != UnitState.Gathering && unit.State != UnitState.Returning)
			{
				continue;
			}
			ResNode resNode = w.GetEntity(unit.TargetId) as ResNode;
			Building building = ((resNode == null) ? (w.GetEntity(unit.TargetId) as Building) : null);
			if (building == null || building.Type != BuildingType.Farm)
			{
				switch (resNode?.Kind ?? unit.CarryKind)
				{
				case ResType.Gold:
					num++;
					break;
				case ResType.Wood:
					num2++;
					break;
				default:
					num3++;
					break;
				}
			}
		}
		AssignFarmWorkers(w);
		Expand(w);
		Building building2 = NearestFoeCastle(w);
		if (building2 != null)
		{
			for (int j = 0; j < _ownPeasants.Count; j++)
			{
				Unit unit2 = _ownPeasants[j];
				if (unit2.Alive && unit2.Team == Team && unit2.Type == UnitType.Peasant && (unit2.State == UnitState.Gathering || unit2.State == UnitState.Returning) && w.GetEntity(unit2.TargetId) is ResNode { Alive: not false } resNode2 && !(resNode2.DistTo(building2) >= 14f))
				{
					ResNode resNode3 = PickNodeFor(w, resNode2.Kind, unit2.X, unit2.Z);
					if (resNode3 != null)
					{
						w.CommandGather(new List<int>(1) { unit2.Id }, resNode3.Id);
					}
					else
					{
						unit2.State = UnitState.Idle;
						unit2.TargetId = -1;
					}
				}
			}
		}
		for (int k = 0; k < _ownPeasants.Count; k++)
		{
			Unit unit3 = _ownPeasants[k];
			if (unit3.Alive && unit3.Team == Team && unit3.Type == UnitType.Peasant && unit3.State == UnitState.Idle)
			{
				ResType resType = PickResource(w, p, num, num2, num3);
				switch (resType)
				{
				case ResType.Gold:
					num++;
					break;
				case ResType.Wood:
					num2++;
					break;
				default:
					num3++;
					break;
				}
				ResNode resNode4 = PickNodeFor(w, resType, unit3.X, unit3.Z);
				if (resNode4 != null)
				{
					w.CommandGather(new List<int>(1) { unit3.Id }, resNode4.Id);
				}
			}
		}
		if (num + num2 + num3 < 4)
		{
			return;
		}
		WorkerPlan workerPlan = PlanWorkers(w);
		int num4 = workerPlan.Gold - num;
		int num5 = workerPlan.Wood - num2;
		int num6 = workerPlan.Stone - num3;
		ResType resType2;
		int num7;
		if (num4 >= num5 && num4 >= num6)
		{
			resType2 = ResType.Gold;
			num7 = num4;
		}
		else if (num5 >= num6)
		{
			resType2 = ResType.Wood;
			num7 = num5;
		}
		else
		{
			resType2 = ResType.Stone;
			num7 = num6;
		}
		ResType resType3;
		int num8;
		if (num4 <= num5 && num4 <= num6)
		{
			resType3 = ResType.Gold;
			num8 = num4;
		}
		else if (num5 <= num6)
		{
			resType3 = ResType.Wood;
			num8 = num5;
		}
		else
		{
			resType3 = ResType.Stone;
			num8 = num6;
		}
		if (num7 <= 0 || num8 >= 0 || resType2 == resType3)
		{
			return;
		}
		int num9 = Math.Min(Math.Min(num7, -num8), 3);
		for (int l = 0; l < num9; l++)
		{
			Unit unit4 = FindGatherer(w, resType3, 22f, _ownPeasants);
			if (unit4 == null)
			{
				return;
			}
			ResNode resNode5 = PickNodeFor(w, resType2, unit4.X, unit4.Z);
			if (resNode5 == null)
			{
				return;
			}
			w.CommandGather(new List<int>(1) { unit4.Id }, resNode5.Id);
		}
		for (int m = 0; m < 3; m++)
		{
			KindOutlook kindOutlook = _outlook[m];
			if (kindOutlook.Points == 0 || kindOutlook.SecondsLeft > 60f)
			{
				continue;
			}
			float num10 = Math.Max(0.1f, Defs.GatherRateFor((ResType)m));
			int num11 = Math.Max(1, (int)(kindOutlook.Amount / (num10 * 60f)));
			if (kindOutlook.Gatherers <= num11 || BankOf(p, (ResType)m) < 150)
			{
				continue;
			}
			ResType resType4 = NextNeed(w, p, (ResType)m);
			if (resType4 == (ResType)m)
			{
				continue;
			}
			Unit unit5 = FindGatherer(w, (ResType)m, 22f, _ownPeasants);
			if (unit5 != null)
			{
				ResNode resNode6 = PickNodeFor(w, resType4, unit5.X, unit5.Z);
				if (resNode6 != null)
				{
					w.CommandGather(new List<int>(1) { unit5.Id }, resNode6.Id);
					break;
				}
			}
		}
	}

	private static int BankOf(PlayerState p, ResType k)
	{
		return k switch
		{
			ResType.Wood => p.Wood, 
			ResType.Gold => p.Gold, 
			_ => p.Stone, 
		};
	}

	private ResType NextNeed(World w, PlayerState p, ResType except)
	{
		float num = ((except == ResType.Gold) ? (-1f) : (Math.Max(0f, 250f - (float)p.Gold) / (w.Income[(int)Team, 0] + 0.05f) * RiskFactor(ResType.Gold, p.Gold)));
		float num2 = ((except == ResType.Wood) ? (-1f) : (Math.Max(0f, WoodGoal(w) - p.Wood) / (w.Income[(int)Team, 1] + 0.05f) * RiskFactor(ResType.Wood, p.Wood)));
		float num3 = ((except == ResType.Stone) ? (-1f) : (((w.CountBuildings(Team, BuildingType.Tower) < TowerTarget) ? Math.Max(0f, 90f - (float)p.Stone) : 0f) / (w.Income[(int)Team, 2] + 0.05f) * RiskFactor(ResType.Stone, p.Stone)));
		if (num3 >= num && num3 >= num2)
		{
			return ResType.Stone;
		}
		if (num2 >= num)
		{
			return ResType.Wood;
		}
		return ResType.Gold;
	}

	private WorkerPlan PlanWorkers(World w)
	{
		WorkerPlan result = default(WorkerPlan);
		PlayerState playerState = w.Players[(int)Team];
		int num = w.CountBuildings(Team, BuildingType.Farm);
		int num2 = w.CountBuildings(Team, BuildingType.House);
		int num3 = w.CountBuildings(Team, BuildingType.Barracks);
		int num4 = w.CountBuildings(Team, BuildingType.Tower);
		int num5 = s_Peasants(w);
		float num6 = 40f;
		int num7 = HouseTargetFor(w) - num2;
		int num8 = FarmTargetFor(w) - num;
		int num9 = Math.Max(0, WantBarracks(w) - num3);
		int num10 = Math.Max(0, TowerTarget - num4);
		if (num7 > 0)
		{
			num6 += (float)(num7 * Defs.Building(BuildingType.House).CostWood);
		}
		if (num8 > 0)
		{
			num6 += (float)(num8 * Defs.Building(BuildingType.Farm).CostWood);
		}
		if (num9 > 0)
		{
			num6 += (float)(num9 * Defs.Building(BuildingType.Barracks).CostWood);
		}
		if (num10 > 0)
		{
			num6 += (float)(num10 * Defs.Building(BuildingType.Tower).CostWood);
		}
		Building building = w.NearestCastle(Team, 0f, 0f);
		if (building != null && w.Time > 200f)
		{
			float num11 = 0f;
			for (int i = 0; i < w.Nodes.Count; i++)
			{
				ResNode resNode = w.Nodes[i];
				if (resNode.Alive && resNode.Kind == ResType.Gold && !(resNode.DistTo(building) > 25f))
				{
					num11 += resNode.Amount;
				}
			}
			if (num11 < 1200f)
			{
				num6 += (float)Defs.Building(BuildingType.Warehouse).CostWood;
			}
		}
		result.WoodSpend = num6;
		int num12 = CountArmyField(w);
		int val = Math.Max(1, num3) * 6;
		float num13 = AvgCost(gold: true);
		float num14 = AvgCost(gold: false);
		int val2 = (int)Math.Floor(((float)playerState.Gold + w.Income[(int)Team, 0] * 120f * 0.9f) / Math.Max(1f, num13));
		int num15 = Math.Min(Math.Min(Math.Max(0, ArmyTargetFor(w) - num12), val), val2);
		int num16 = Math.Min(Math.Min(Math.Max(0, PeasantTargetFor(w) - num5), 10), 12);
		float num17 = (float)num15 * num13;
		float num18 = (float)num15 * num14 + (float)(num16 * Defs.Unit(UnitType.Peasant).CostFood) + 40f;
		if (PickUpgradeTarget(w) != 0)
		{
			num17 += 100f;
		}
		float num19 = Math.Max(0, TowerTarget - num4) * Defs.Building(BuildingType.Tower).CostStone;
		if (num12 >= 8 && (float)playerState.Wood >= 200f)
		{
			num19 += 80f;
		}
		num6 = Math.Max(0f, num6 - Math.Max(0f, (float)playerState.Wood - 30f));
		num17 = Math.Max(0f, num17 - Math.Max(0f, (float)playerState.Gold - 50f));
		num18 = Math.Max(0f, num18 - Math.Max(0f, (float)playerState.Food - 70f));
		num19 = Math.Max(0f, num19 - Math.Max(0f, (float)playerState.Stone - 20f));
		result.GoldSpend = num17;
		result.FoodSpend = num18;
		result.WoodSpend = num6;
		result.StoneSpend = num19;
		int value = (int)Math.Ceiling(num18 / 120f / 0.4f);
		result.Farm = Math.Clamp(value, 0, num * 2);
		int num20 = Math.Max(0, num5 - result.Farm);
		float num21 = SimTuning.GatherRate[0] * 0.62f * 120f;
		float num22 = SimTuning.GatherRate[1] * 0.62f * 120f;
		float num23 = SimTuning.GatherRate[2] * 0.62f * 120f;
		int num24 = (int)Math.Ceiling(num17 / num21);
		int num25 = (int)Math.Ceiling(num6 / num22);
		int num26 = (int)Math.Ceiling(num19 / num23);
		if (_outlook[0].Points == 0)
		{
			num24 = 0;
		}
		if (_outlook[1].Points == 0)
		{
			num25 = 0;
		}
		if (_outlook[2].Points == 0)
		{
			num26 = 0;
		}
		bool flag = num26 > 0;
		bool flag2 = num25 > 0;
		if (num25 > 0 && num25 < 2)
		{
			num25 = 2;
		}
		if (num24 > 0 && num24 < 3)
		{
			num24 = 3;
		}
		int num27 = num24 + num25 + num26;
		if (num27 > num20 && num27 > 0)
		{
			float num28 = (float)num20 / (float)num27;
			num24 = (int)Math.Floor((float)num24 * num28);
			num25 = (int)Math.Floor((float)num25 * num28);
			num26 = (int)Math.Floor((float)num26 * num28);
			if (flag && num26 == 0 && num20 >= 4)
			{
				num26 = 1;
				if (num24 > 2)
				{
					num24--;
				}
				else if (num25 > 2)
				{
					num25--;
				}
			}
			if (flag2 && num25 == 0 && num20 >= 4)
			{
				num25 = 1;
				if (num24 > 2)
				{
					num24--;
				}
			}
			int num29 = num20 - (num24 + num25 + num26);
			while (num29-- > 0)
			{
				if (num24 > num25 && num24 > num26)
				{
					num24++;
				}
				else if (num25 >= num26)
				{
					num25++;
				}
				else
				{
					num26++;
				}
			}
			if (flag && num20 >= 5 && num26 < 2)
			{
				int num30 = 2 - num26;
				while (num30-- > 0)
				{
					if (num24 > 2)
					{
						num24--;
					}
					else if (num25 > 2)
					{
						num25--;
					}
					num26++;
				}
			}
		}
		result.Gold = num24;
		result.Wood = num25;
		result.Stone = num26;
		return result;
	}

	private float AvgCost(bool gold)
	{
		float num = 0f;
		float num2 = 0f;
		for (int i = 1; i <= 4; i++)
		{
			float num3 = _weight[i];
			if (!(num3 <= 0f))
			{
				UnitDef unitDef = Defs.Units[i];
				num += num3 * (float)(gold ? unitDef.CostGold : unitDef.CostFood);
				num2 += num3;
			}
		}
		if (!(num2 > 0.01f))
		{
			if (!gold)
			{
				return 20f;
			}
			return 40f;
		}
		return num / num2;
	}

	private int CountArmyField(World w)
	{
		int num = 0;
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.Team == Team && unit.IsMilitary)
			{
				num++;
			}
		}
		return num;
	}

	private int WantBarracks(World w, int military)
	{
		int num = ArmyTargetFor(w);
		int num2 = 1;
		if (num >= BarracksTwoAtArmy || military >= 8)
		{
			num2 = 2;
		}
		if (num >= 30 || military >= 20)
		{
			num2 = Math.Min(num2 + 1, BarracksCap);
		}
		if (IsSurplusRich(w))
		{
			// 2026-12-23 F：资源过剩时尽早多开兵营，把钱变成持续产兵能力。
			int num3 = Math.Min(10, 3 + num / 20);
			if (num3 > num2)
			{
				num2 = num3;
			}
		}
		return num2;
	}

	private int WantBarracks(World w)
	{
		return WantBarracks(w, CountArmyField(w));
	}

	private ResType PickResource(World w, PlayerState p, int golders, int wooders, int stoners)
	{
		WorkerPlan workerPlan = PlanWorkers(w);
		// 2026-12-23 F：兵种配比动态调资源；骑兵/以太金为主时优先采金，步兵/弓兵多则补木。
		float goldBias = 1f, woodBias = 1f;
		if (Stance == Posture.Rush) { goldBias = 1.12f; woodBias = 0.94f; }
		else if (Stance == Posture.Turtle) { goldBias = 0.95f; woodBias = 1.08f; }
		if (IsSurplusRich(w)) { woodBias *= 1.08f; goldBias *= 1.05f; }
		int num = (int)Math.Round((workerPlan.Gold - golders) * goldBias);
		int num2 = (int)Math.Round((workerPlan.Wood - wooders) * woodBias);
		int num3 = workerPlan.Stone - stoners;
		if (num3 > 0 && num3 >= num && num3 >= num2)
		{
			return ResType.Stone;
		}
		if (num2 >= num)
		{
			return ResType.Wood;
		}
		return ResType.Gold;
	}

	private void AssignFarmWorkers(World w)
	{
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		var farms = w.BuildingsOf(Team, BuildingType.Farm);
		for (int i = 0; i < farms.Count; i++)
		{
			Building building = farms[i];
			if (building.Alive && building.Complete)
			{
				num++;
			}
		}
		if (num == 0)
		{
			return;
		}
		for (int j = 0; j < w.Units.Count; j++)
		{
			Unit unit = w.Units[j];
			if (unit.Alive && unit.Team == Team && unit.Type == UnitType.Peasant && unit.State == UnitState.Gathering)
			{
				num3++;
				if (w.GetEntity(unit.TargetId) is Building { Type: BuildingType.Farm })
				{
					num2++;
				}
			}
		}
		PlayerState playerState = w.Players[(int)Team];
		int num4 = PlanWorkers(w).Farm;
		if (num4 < num && playerState.Food < 60)
		{
			num4 = num;
		}
		if (playerState.Food >= w.FoodCap(Team) && playerState.Wood < 400)
		{
			num4 = Math.Min(num4, num);
		}
		int num5 = ((Math.Max(0, playerState.PopCap - playerState.Pop) > 6) ? 600 : 300);
		if (playerState.Food < num5)
		{
			num4 = Math.Max(num4, Math.Min(num, 6));
		}
		if (num2 > num4)
		{
			ResType kind = ((playerState.Wood < 400) ? ResType.Wood : ((playerState.Gold >= 400) ? ((playerState.Stone >= 90) ? ResType.Wood : ResType.Stone) : ResType.Gold));
			for (int num6 = num2; num6 > num4; num6--)
			{
				Unit unit2 = FindFarmWorker(w);
				if (unit2 == null)
				{
					break;
				}
				ResNode resNode = PickNodeFor(w, kind, unit2.X, unit2.Z);
				if (resNode == null)
				{
					break;
				}
				w.CommandGather(new List<int>(1) { unit2.Id }, resNode.Id);
			}
			return;
		}
		int num7 = num4 - num2;
		if (num7 <= 0)
		{
			return;
		}
		for (int k = 0; k < num7; k++)
		{
			Unit unit3 = null;
			for (int l = 0; l < w.Units.Count; l++)
			{
				if (unit3 != null)
				{
					break;
				}
				Unit unit4 = w.Units[l];
				if (unit4.Alive && unit4.Team == Team && unit4.Type == UnitType.Peasant && unit4.State == UnitState.Idle)
				{
					unit3 = unit4;
				}
			}
			if (unit3 == null && (num3 > 7 || playerState.Food < 100))
			{
				unit3 = FindGatherer(w, ResType.Stone, 22f);
			}
			if (unit3 == null && (num3 > 9 || playerState.Food < 100))
			{
				unit3 = FindGatherer(w, (playerState.Gold < playerState.Wood) ? ResType.Wood : ResType.Gold, 22f);
			}
			if (unit3 == null)
			{
				break;
			}
			Building building3 = NearestOwnFarm(w, unit3.X, unit3.Z);
			if (building3 == null)
			{
				break;
			}
			w.CommandGather(new List<int>(1) { unit3.Id }, building3.Id);
		}
	}

	private Unit FindFarmWorker(World w)
	{
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit = w.Units[i];
			if (unit.Alive && unit.Team == Team && unit.Type == UnitType.Peasant && unit.State == UnitState.Gathering && w.GetEntity(unit.TargetId) is Building { Type: BuildingType.Farm })
			{
				return unit;
			}
		}
		return null;
	}

	private Building NearestOwnFarm(World w, float x, float z)
	{
		Building result = null;
		float num = float.MaxValue;
		var farms = w.BuildingsOf(Team, BuildingType.Farm);
		for (int i = 0; i < farms.Count; i++)
		{
			Building building = farms[i];
			if (building.Alive && building.Complete)
			{
				float num2 = building.DistTo(x, z);
				if (num2 < num)
				{
					num = num2;
					result = building;
				}
			}
		}
		return result;
	}

	private Unit FindGatherer(World w, ResType kind, float maxHomeDist = float.MaxValue, List<Unit> peasants = null)
	{
		Building building = ((maxHomeDist < float.MaxValue) ? w.NearestCastle(Team, 0f, 0f) : null);
		Unit unit = null;
		int count = peasants != null ? peasants.Count : w.Units.Count;
		for (int i = 0; i < count; i++)
		{
			Unit unit2 = peasants != null ? peasants[i] : w.Units[i];
			if (unit2.Alive && unit2.Team == Team && unit2.Type == UnitType.Peasant && unit2.State == UnitState.Gathering && w.GetEntity(unit2.TargetId) is ResNode resNode && resNode.Kind == kind && (building == null || (!(unit2.DistTo(building.X, building.Z) > maxHomeDist) && (resNode == null || !(resNode.DistTo(building.X, building.Z) > maxHomeDist)))))
			{
				if (unit2.Carry < 0.1f)
				{
					return unit2;
				}
				if (unit == null)
				{
					unit = unit2;
				}
			}
		}
		return unit;
	}

	private bool TryBuild(World w, BuildingType type)
	{
		Building building = w.NearestCastle(Team, 0f, 0f);
		float num = building?.X ?? 0f;
		float num2 = building?.Z ?? 0f;
		Unit unit = PickBuilder(w, num, num2);
		if (unit == null)
		{
			return false;
		}
		float num3 = 0f;
		float num4 = 0f;
		Building building2 = NearestFoeCastle(w);
		if (building2 != null && building != null)
		{
			num3 = building2.X - building.X;
			num4 = building2.Z - building.Z;
			float num5 = (float)Math.Sqrt(num3 * num3 + num4 * num4);
			if (num5 > 0.01f)
			{
				num3 /= num5;
				num4 /= num5;
			}
			else
			{
				num3 = 0f;
				num4 = 0f;
			}
		}
		int footprint = Defs.Building(type).Footprint;
		w.Map.WorldToCell(num, num2, out var cx, out var cz);
		for (int i = 4; i <= 16; i++)
		{
			for (int j = -i; j <= i; j++)
			{
				for (int k = -i; k <= i; k++)
				{
					if (Math.Abs(k) != i && Math.Abs(j) != i)
					{
						continue;
					}
					int num6 = cx + k;
					int num7 = cz + j;
					if (!CanPlace(w, num6, num7, footprint))
					{
						continue;
					}
					if (num3 != 0f || num4 != 0f)
					{
						w.Map.CellToWorld(num6, num7, out var wx, out var wz);
						float num8 = wx - num;
						float num9 = wz - num2;
						float num10 = (float)Math.Sqrt(num8 * num8 + num9 * num9);
						if (num10 > 0.01f && (num8 * num3 + num9 * num4) / num10 > 0.75f)
						{
							continue;
						}
					}
					if (!WouldCloseCorridors(w, type, num6, num7, cx, cz))
					{
						return w.CommandBuild(unit.Id, type, num6, num7);
					}
				}
			}
		}
		return false;
	}

	/// <summary>2026-12-23 G：在已有分矿仓库附近布置一座固定瞭望塔，扩大矿区/路口视野。</summary>
	private bool TryBuildNearDepotWatchtower(World w)
	{
		Building home = w.NearestCastle(Team, 0f, 0f);
		if (home == null) return false;
		Building depot = null;
		var warehouses = w.BuildingsOf(Team, BuildingType.Warehouse);
		for (int i = 0; i < warehouses.Count; i++)
		{
			var b = warehouses[i];
			if (b.Alive && b.Complete && b.DistTo(home) > 18f)
			{
				depot = b;
				break;
			}
		}
		if (depot == null) return false;
		var watchtowers = w.BuildingsOf(Team, BuildingType.Watchtower);
		for (int i = 0; i < watchtowers.Count; i++)
		{
			var b = watchtowers[i];
			if (b.Alive && b.DistTo(depot) < 14f) return false;
		}
		Unit builder = PickBuilder(w, depot.X, depot.Z);
		if (builder == null) return false;
		w.Map.WorldToCell(depot.X + 3f, depot.Z - 3f, out var cx, out var cz);
		if (!w.Map.NearestPassable(depot.X + 3f, depot.Z - 3f, out cx, out cz)) return false;
		if (!CanPlace(w, cx, cz, Defs.Building(BuildingType.Watchtower).Footprint)) return false;
		return w.CommandBuild(builder.Id, BuildingType.Watchtower, cx, cz);
	}

	/// <summary>2026-12-23 G-1：把箭塔放到矿区与敌方来路的交会处，而不是只按数量堆在主城旁。</summary>
	private bool TryBuildStrategicTower(World w)
	{
		Building home = w.NearestCastle(Team, 0f, 0f);
		Building foe = NearestFoeCastle(w);
		if (home == null || foe == null) return false;
		// G-2：敌方侦察构成会改变塔位：骑兵威胁提高前压拦截；远程威胁提高近矿/近城防守。
		bool enemyCavalryHeavy = _intel.Cavalry >= Math.Max(2, _intel.Total / 3);
		bool enemyRangedHeavy = _intel.Archers >= Math.Max(2, _intel.Total / 3);
		float fx = foe.X - home.X, fz = foe.Z - home.Z;
		float fl = (float)Math.Sqrt(fx * fx + fz * fz);
		if (fl < 0.01f) return false;
		fx /= fl; fz /= fl;
		// 优先选择分矿矿区：敌方来路方向与矿区距离的加权评分。
		ResNode targetNode = null;
		float best = 0f;
		for (int i = 0; i < w.Nodes.Count; i++)
		{
			var n = w.Nodes[i];
			if (!n.Alive || n.Kind == ResType.Stone || n.DistTo(home) < 20f || n.DistTo(home) > 90f) continue;
			float nx = n.X - home.X, nz = n.Z - home.Z;
			float nl = (float)Math.Sqrt(nx * nx + nz * nz);
			float score = 0.45f + 0.55f * (nx * fx + nz * fz) / Math.Max(1f, nl) - nl / 260f;
			if (enemyCavalryHeavy) score += -nl / 180f + 0.15f;
			if (enemyRangedHeavy) score += 0.22f - Math.Abs(nl - 28f) / 80f;
			if (score > best) { best = score; targetNode = n; }
		}
		float tx, tz;
		if (targetNode != null)
		{
			// 矿区朝敌方一侧再前推一些，塔覆盖矿区同时封锁接近路线。
			float push = enemyCavalryHeavy ? 7f : (enemyRangedHeavy ? 1f : 2f);
			tx = targetNode.X + fx * push;
			tz = targetNode.Z + fz * push;
		}
		else
		{
			tx = home.X + fx * 20f;
			tz = home.Z + fz * 20f;
		}
		Unit builder = PickBuilder(w, tx, tz);
		if (builder == null) return false;
		int gx, gy;
		w.Map.WorldToCell(tx, tz, out gx, out gy);
		if (!w.Map.NearestPassable(tx, tz, out gx, out gy)) return false;
		// 2026-12-23 H：主城附近若己方塔已经覆盖，不重复叠加同一战略位。
		int dup = 0;
		var towers = w.BuildingsOf(Team, BuildingType.Tower);
		for (int i = 0; i < towers.Count; i++)
		{
			var b = towers[i];
			if (b.Alive && b.DistTo(tx, tz) < 16f) dup++;
		}
		if (dup > 0) return false;
		if (!CanPlace(w, gx, gy, Defs.Building(BuildingType.Tower).Footprint)) return false;
		if (WouldCloseCorridors(w, BuildingType.Tower, gx, gy, gx, gy)) return false;
		// 不把箭塔放在已有箭塔覆盖区内。
		for (int i = 0; i < towers.Count; i++)
		{
			var b = towers[i];
			if (b.Alive && b.DistTo(tx, tz) < 12f) return false;
		}
		return w.CommandBuild(builder.Id, BuildingType.Tower, gx, gy);
	}

	private static bool WouldCloseCorridors(World w, BuildingType type, int gx, int gy, int bx, int by)
	{
		BuildingFootprint.Bounds(Defs.Building(type).Footprint, gx, gy, out var x, out var y, out var x2, out var y2);
		int num = 0;
		int num2 = 0;
		int[] array = new int[8] { 1, -1, 0, 0, 1, 1, -1, -1 };
		int[] array2 = new int[8] { 0, 0, 1, -1, 1, -1, 1, -1 };
		for (int i = 0; i < 8; i++)
		{
			bool flag = false;
			bool flag2 = false;
			for (int j = 4; j <= 18; j++)
			{
				int num3 = bx + array[i] * j;
				int num4 = by + array2[i] * j;
				if (w.Map.InBounds(num3, num4) && w.Map.IsPassable(num3, num4) && !w.Map.IsBlocked(num3, num4))
				{
					flag = true;
					if (num3 < x || num3 > x2 || num4 < y || num4 > y2)
					{
						flag2 = true;
						break;
					}
				}
			}
			if (flag)
			{
				num++;
			}
			if (flag2)
			{
				num2++;
			}
		}
		int num5 = Math.Min(4, num);
		if (num > 0)
		{
			return num2 < num5;
		}
		return false;
	}

	private static bool CanPlace(World w, int gx, int gy, int cells)
	{
		BuildingFootprint.Bounds(cells, gx, gy, out var x, out var y, out var x2, out var y2);
		for (int i = y; i <= y2; i++)
		{
			for (int j = x; j <= x2; j++)
			{
				if (!w.Map.InBounds(j, i))
				{
					return false;
				}
				if (!w.Map.IsPassable(j, i))
				{
					return false;
				}
				if (w.Map.IsBlocked(j, i))
				{
					return false;
				}
			}
		}
		return true;
	}

	private Unit PickBuilder(World w, float x, float z)
	{
		Unit unit = null;
		Unit result = null;
		float num = float.MaxValue;
		float num2 = float.MaxValue;
		for (int i = 0; i < w.Units.Count; i++)
		{
			Unit unit2 = w.Units[i];
			if (!unit2.Alive || unit2.Team != Team || unit2.Type != 0 || unit2.State == UnitState.Building)
			{
				continue;
			}
			float num3 = unit2.DistTo(x, z);
			if (unit2.State == UnitState.Idle)
			{
				if (num3 < num)
				{
					num = num3;
					unit = unit2;
				}
			}
			else if (num3 < num2)
			{
				num2 = num3;
				result = unit2;
			}
		}
		if (unit == null)
		{
			return result;
		}
		return unit;
	}

	private Building NearestFoeCastle(World w)
	{
		if (w == null)
		{
			return null;
		}
		Building building = w.NearestCastle(Team, 0f, 0f);
		float x = building?.X ?? 0f;
		float z = building?.Z ?? 0f;
		Building result = null;
		float num = float.MaxValue;
		var castles = w.Castles;
		for (int i = 0; i < castles.Count; i++)
		{
			Building building2 = castles[i];
			if (building2.Alive && building2.Complete && building2.Type == BuildingType.Castle && w.IsFoe(Team, building2.Team))
			{
				float num2 = building2.DistTo(x, z);
				if (num2 < num)
				{
					num = num2;
					result = building2;
				}
			}
		}
		return result;
	}

	private Team PrimaryFoe(World w)
	{
		if (w == null)
		{
			return Team.Player;
		}
		for (int i = 0; i < w.PlayerCount; i++)
		{
			Team team = (Team)i;
			if (w.IsFoe(Team, team))
			{
				return team;
			}
		}
		return Team.Player;
	}

	private static Team Enemy(Team t)
	{
		if (t != 0)
		{
			return Team.Player;
		}
		return Team.Enemy;
	}


}
}
