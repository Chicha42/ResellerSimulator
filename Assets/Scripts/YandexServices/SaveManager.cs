using UnityEngine;
using YG;
using System;
using System.Collections.Generic;

public class SaveManager : MonoBehaviour
{
    public static SaveManager Instance;

    public List<CarData> allCarsCatalog = new List<CarData>();

    private const string LOCAL_KEY = "wheeldealer_save";
    private const float AUTO_SAVE_INTERVAL = 120f;
    private float autoSaveTimer = 0f;

    public bool Loaded { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private System.Collections.IEnumerator Start()
    {
        // Gameplay can also open after the SDK's initial event on the main menu.
        yield return null;
        yield return new WaitUntil(() => YG2.isSDKEnabled);
        LoadOnStart();
        Loaded = true;
        RepairManager.Instance?.ResumeJobs();
        UIManager.Instance?.UpdateTopBar();
        GarageManager.Instance?.RefreshGarage();
    }

    private void Update()
    {
        // Автосохранение раз в 2 минуты
        autoSaveTimer += Time.unscaledDeltaTime;
        if (autoSaveTimer >= AUTO_SAVE_INTERVAL)
        {
            autoSaveTimer = 0f;
            Debug.Log("[SAVE] Автосохранение раз в 2 минуты");
            SaveAll();
        }
    }

    // Сохранение при закрытии игры и при сворачивании (мобильные платформы)
    private void OnApplicationQuit() => SaveAll();
    private void OnApplicationFocus(bool focused)
    {
        if (!focused && PlayerData.Instance != null && PlayerData.Instance.InTutorial) SaveAll();
    }
    private void OnApplicationPause(bool pause) { if (pause) SaveAll(); }


    public void SaveAll()
    {
        if (!Loaded || PlayerData.Instance == null) return;
        SaveData data = CollectFromPlayerData();
        string json = JsonUtility.ToJson(data);
        YG2.saves.wheelDealerProfile = json;

        // 1. Сохраняем локально (LocalStorage)
        PlayerPrefs.SetString(LOCAL_KEY, json);
        PlayerPrefs.Save();

        // 2. Сохраняем ключевые числа в облако YG2
        if (!PlayerData.Instance.InTutorial && RetentionManager.Instance != null)
        {
            var r = RetentionManager.Instance.Export();
            YG2.SetState("cloud_daily_streak", r.dailyStreak);
            YG2.SetState("cloud_daily_date", r.lastDailyClaimDate);
            YG2.SetState("cloud_missions_date", r.missionsDate);
            YG2.SetState("cloud_money", data.money);
            YG2.SetState("cloud_sales", data.totalSalesCount);
            YG2.SetState("cloud_diag", data.diagnostLevel);
            YG2.SetState("cloud_ware", data.warehouseLevel);
            YG2.SetState("cloud_garage", data.garageLevel);
            YG2.SetState("cloud_trend_x100", Mathf.RoundToInt(data.marketTrend * 100f));
            YG2.SetState("cloud_tick", data.actionTick);
            YG2.SetState("cloud_haggle_tick", data.lastHaggleSessionTick);
        }

        YG2.SaveProgress();
        Debug.Log("[SAVE] Сохранено локально + ключевые числа в облако");
    }

    private SaveData CollectFromPlayerData()
    {
        var p = PlayerData.Instance;
        SaveData data = new SaveData
        {
            savedAt = DateTime.UtcNow.Ticks,
            tutorial = p.tutorial,
            money = p.money,
            totalSalesCount = p.totalSalesCount,
            diagnostLevel = p.diagnostLevel,
            warehouseLevel = p.warehouseLevel,
            garageLevel = p.garageLevel,
            marketTrend = p.marketTrend,
            actionTick = p.actionTick,
            lastHaggleSessionTick = p.lastHaggleSessionTick
        };

        // Переносим все машины из гаража в сохраняемый формат
        foreach (var car in p.garage)
        {
            CarSave cs = new CarSave
            {
                carDataId = car.data.id,
                segment = car.segment,
                conditionPercent = car.conditionPercent,
                conditionName = car.conditionName,
                buyPrice = car.buyPrice,
                totalRepairPaid = car.totalRepairPaid,
                defects = new List<DefectSave>()
            };

            foreach (var d in car.defects)
            {
                cs.defects.Add(new DefectSave
                {
                    type = (int)d.type,
                    baseRepairCost = d.baseRepairCost,
                    sellBonus = d.sellBonus,
                    repairDuration = d.repairDurationSeconds,
                    repairRemaining = d.isRepairing ? d.repairSecondsRemaining : 0f,
                    isFixed = d.isFixed
                });
            }

            data.garage.Add(cs);
        }

        // Забираем состояние retention-системы (миссии, daily reward, достижения)
        if (RetentionManager.Instance != null)
            data.retention = RetentionManager.Instance.Export();

        return data;
    }


    private static SaveData ReadProfile(string json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonUtility.FromJson<SaveData>(json); }
        catch (ArgumentException e) { Debug.LogWarning("[LOAD] " + e.Message); return null; }
    }

    private void LoadOnStart()
    {
        // Restore the tutorial, garage and balance from one checkpoint, never from different steps.
        var data = ReadProfile(PlayerPrefs.GetString(LOCAL_KEY));
        var cloud = ReadProfile(YG2.saves.wheelDealerProfile);
        if (cloud != null && (data == null || cloud.savedAt > data.savedAt)) data = cloud;
        var p = PlayerData.Instance;
        if (data != null && data.savedAt > 0)
        {
            p.tutorial = data.tutorial ?? new TutorialProgress();
            p.tutorial.hints ??= new List<string>();
            ApplyToPlayerData(data);
            return;
        }

        // Import profiles from before checkpoints were included in the save.
        if (data != null) ApplyToPlayerData(data);
        if (YG2.GetState("cloud_money") > 0 && (data == null || YG2.GetState("cloud_tick") > data.actionTick))
        {
            p.money = YG2.GetState("cloud_money");
            p.totalSalesCount = YG2.GetState("cloud_sales");
            p.diagnostLevel = YG2.GetState("cloud_diag");
            p.warehouseLevel = YG2.GetState("cloud_ware");
            p.garageLevel = YG2.GetState("cloud_garage");
            int trend = YG2.GetState("cloud_trend_x100");
            p.marketTrend = trend > 0 ? trend / 100f : 1f;
            p.actionTick = YG2.GetState("cloud_tick");
            p.lastHaggleSessionTick = YG2.GetState("cloud_haggle_tick");
        }
        p.tutorial.started = PlayerPrefs.GetInt("wheeldealer_tutorial_started") != 0;
        p.tutorial.finished = PlayerPrefs.GetInt("wheeldealer_tutorial_finished") != 0;
        p.tutorial.step = PlayerPrefs.GetInt("wheeldealer_tutorial_step");
    }

    private void ApplyToPlayerData(SaveData data)
    {
        var p = PlayerData.Instance;
        p.money = data.money;
        p.totalSalesCount = data.totalSalesCount;
        p.diagnostLevel = data.diagnostLevel;
        p.warehouseLevel = data.warehouseLevel;
        p.garageLevel = data.garageLevel;
        p.marketTrend = data.marketTrend;
        p.actionTick = data.actionTick;
        p.lastHaggleSessionTick = data.lastHaggleSessionTick;

        RebuildGarage(data.garage);

        // Применяем загруженное состояние retention-системы
        if (RetentionManager.Instance != null)
            RetentionManager.Instance.Import(data.retention);

        UIManager.Instance?.UpdateTopBar();
        GarageManager.Instance?.RefreshGarage();
    }

    private void RebuildGarage(List<CarSave> saved)
    {
        var p = PlayerData.Instance;
        p.garage.Clear();

        if (saved == null) return;
        var market = FindFirstObjectByType<MarketManager>(FindObjectsInactive.Include);
        foreach (var cs in saved)
        {
            // Ищем CarData в каталоге по id
            CarData data = allCarsCatalog.Find(c => c != null && c.id == cs.carDataId);
            data ??= market?.catalog.Find(c => c != null && c.id == cs.carDataId);
            if (data == null)
            {
                Debug.LogWarning($"[LOAD] Машина с id={cs.carDataId} не найдена в каталоге — пропущена");
                continue;
            }

            // Создаём "пустой" инстанс и вручную перезаписываем его поля
            CarInstance car = new CarInstance(data, cs.segment);
            car.conditionPercent = cs.conditionPercent;
            car.conditionName = cs.conditionName;
            car.buyPrice = cs.buyPrice;
            car.totalRepairPaid = cs.totalRepairPaid;

            car.defects.Clear();
            foreach (var ds in cs.defects)
            {
                car.defects.Add(new DefectInfo
                {
                    type = (DefectType)ds.type,
                    defectName = GetDefectName((DefectType)ds.type),
                    baseRepairCost = ds.baseRepairCost,
                    sellBonus = ds.sellBonus,
                    isRepairing = !ds.isFixed && ds.repairRemaining > 0,
                    repairSecondsRemaining = ds.repairRemaining,
                    repairDurationSeconds = ds.repairDuration,
                    isFixed = ds.isFixed
                });
            }

            p.garage.Add(car);
        }

        Debug.Log($"[LOAD] Восстановлено машин: {p.garage.Count}");
    }

    private string GetDefectName(DefectType type)
    {
        return type switch
        {
            DefectType.Body => "Кузов",
            DefectType.Engine => "Двигатель",
            DefectType.Suspension => "Подвеска",
            DefectType.Wheels => "Колёса",
            DefectType.Interior => "Салон",
            _ => "Дефект"
        };
    }


    public void WipeAll()
    {
        // 1. Локально
        YG2.saves.wheelDealerProfile = null;
        PlayerPrefs.DeleteKey(LOCAL_KEY);
        PlayerPrefs.DeleteKey("wheeldealer_tutorial_started");
        PlayerPrefs.DeleteKey("wheeldealer_tutorial_finished");
        PlayerPrefs.DeleteKey("wheeldealer_tutorial_step");
        PlayerPrefs.Save();

        // 2. Облако YG2
        YG2.SetState("cloud_money", 0);
        YG2.SetState("cloud_sales", 0);
        YG2.SetState("cloud_diag", 0);
        YG2.SetState("cloud_ware", 0);
        YG2.SetState("cloud_garage", 0);
        YG2.SetState("cloud_trend_x100", 0);
        YG2.SetState("cloud_tick", 0);
        YG2.SetState("cloud_haggle_tick", 0);
        YG2.SetState("cloud_daily_streak", 0);
        YG2.SetState("cloud_daily_date", 0);
        YG2.SetState("cloud_missions_date", 0);
        YG2.SaveProgress();

        // 3. Сбрасываем данные игрока в исходное состояние
        var p = PlayerData.Instance;
        p.tutorial = new TutorialProgress();
        p.money = 25000;
        p.totalSalesCount = 0;
        p.diagnostLevel = 0;
        p.warehouseLevel = 0;
        p.garageLevel = 0;
        p.marketTrend = 1f;
        p.actionTick = 0;
        p.lastHaggleSessionTick = -999;
        p.garage.Clear();

        // Сбрасываем retention-систему (миссии, daily reward, достижения)
        RetentionManager.Instance?.ResetAll();
        RepairManager.Instance?.ResumeJobs();
        TutorialManager.Instance?.Restart();

        // 4. Обновляем интерфейс
        UIManager.Instance?.UpdateTopBar();
        GarageManager.Instance?.RefreshGarage();

        Debug.Log("[SAVE] Прогресс полностью сброшен");
    }
}