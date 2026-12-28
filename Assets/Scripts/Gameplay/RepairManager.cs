using System.Collections.Generic;
using UnityEngine;

/// <summary>Each paid defect runs independently, including simultaneous repairs on one car.</summary>
public sealed class RepairManager : MonoBehaviour
{
    public static RepairManager Instance { get; private set; }
    private sealed class RepairJob { public CarInstance car; public DefectInfo defect; public bool hintChecked; }
    private readonly List<RepairJob> _active = new List<RepairJob>();

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
    }

    private void OnDestroy() { if (Instance == this) Instance = null; }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            var job = _active[i];
            var defect = job.defect;
            if (!job.hintChecked && defect.repairDurationSeconds - defect.repairSecondsRemaining >= 20f)
            {
                job.hintChecked = true;
                var player = PlayerData.Instance;
                if (player.tutorial.repairs >= 2)
                    TutorialManager.Instance?.ShowHintOnce("repair-speedup", "Хочешь быстрее? Ремонт можно ускорить, посмотрев рекламу (необязательно).");
                if (player.garage.Count < player.MaxGarageSlots)
                    TutorialManager.Instance?.ShowHintOnce("second-garage-slot", "Пока ждёшь, купи вторую машину — слотов хватает.");
            }
            if (job.car == null || PlayerData.Instance == null || !PlayerData.Instance.garage.Contains(job.car))
            {
                defect.isRepairing = false;
                _active.RemoveAt(i);
                continue;
            }
            defect.repairSecondsRemaining = Mathf.Max(0f, defect.repairSecondsRemaining - dt);
            if (defect.repairSecondsRemaining > 0f) continue;

            defect.isRepairing = false;
            defect.isFixed = true;
            _active.RemoveAt(i);
            RetentionManager.Instance?.OnDefectsRepaired(1);
            if (GarageManager.Instance != null && GarageManager.Instance.carDetailsModal != null
                && GarageManager.Instance.carDetailsModal.CurrentCar == job.car)
                GarageManager.Instance.carDetailsModal.Refresh();
            GarageManager.Instance?.RefreshGarage();
            UIManager.Instance?.UpdateTopBar();
            SaveManager.Instance?.SaveAll();
        }

        GarageManager.Instance?.carDetailsModal?.RefreshRepairProgress();
    }

    public bool IsRepairing(CarInstance car) => car != null && car.defects.Exists(d => d.isRepairing);

    public bool StartRepair(CarInstance car, DefectInfo defect, int cost, bool batch = false)
    {
        if (car == null || defect == null || defect.isFixed || defect.isRepairing || !car.defects.Contains(defect)
            || !PlayerData.Instance.garage.Contains(car) || cost < 0 || PlayerData.Instance.money < cost)
            return false;

        PlayerData.Instance.money -= cost;
        car.totalRepairPaid += cost;
        defect.repairDurationSeconds = RepairDuration(defect.type, car.segment);
        if (TutorialManager.Instance != null && PlayerData.Instance.tutorialStarted && !PlayerData.Instance.tutorialFinished && PlayerData.Instance.tutorialStep == TutorialManager.RepairStep)
            defect.repairDurationSeconds = 5f;
        defect.repairSecondsRemaining = defect.repairDurationSeconds;
        defect.isRepairing = true;
        _active.Add(new RepairJob { car = car, defect = defect });
        if (!PlayerData.Instance.InTutorial) PlayerData.Instance.tutorial.repairs++;
        if (!batch) CommitRepair();
        return true;
    }

    public void CommitRepair()
    {
        PlayerData.Instance.TickWorld();
        RetentionManager.Instance?.OnMoneyChanged();
        UIManager.Instance?.UpdateTopBar();
        if (PlayerData.Instance.InTutorial) SaveManager.Instance?.SaveAll();
    }

    public void ResumeJobs()
    {
        _active.Clear();
        foreach (var car in PlayerData.Instance.garage)
            foreach (var defect in car.defects)
                if (defect.isRepairing && !defect.isFixed)
                    _active.Add(new RepairJob { car = car, defect = defect });
    }

    public bool CompleteImmediately(CarInstance car, DefectInfo defect)
    {
        if (car == null || defect == null || defect.isFixed || !defect.isRepairing) return false;
        _active.RemoveAll(job => job.car == car && job.defect == defect);
        defect.repairSecondsRemaining = 0f;
        defect.isRepairing = false;
        defect.isFixed = true;
        RetentionManager.Instance?.OnDefectsRepaired(1);
        GarageManager.Instance?.carDetailsModal?.Refresh();
        GarageManager.Instance?.RefreshGarage();
        SaveManager.Instance?.SaveAll();
        return true;
    }

    public void CancelForCar(CarInstance car)
    {
        if (car == null) return;
        foreach (var defect in car.defects)
        {
            if (!defect.isRepairing) continue;
            defect.isRepairing = false;
        }
        _active.RemoveAll(job => job.car == car);
    }

    public float Progress(DefectInfo defect) => defect == null || !defect.isRepairing || defect.repairDurationSeconds <= 0f
        ? (defect != null && defect.isFixed ? 1f : 0f)
        : Mathf.Clamp01(1f - defect.repairSecondsRemaining / defect.repairDurationSeconds);

    // Explicit seconds from the playtest table (including its rounding).
    private static readonly int[,] Durations =
    {
        { 6, 9, 5, 4, 3 },
        { 10, 16, 9, 7, 4 },
        { 15, 23, 13, 10, 5 },
        { 21, 32, 18, 14, 7 },
        { 30, 45, 25, 20, 10 }
    };

    public static float RepairDuration(DefectType type, int zone) =>
        Durations[Mathf.Clamp(zone, 1, 5) - 1, (int)type];
}
