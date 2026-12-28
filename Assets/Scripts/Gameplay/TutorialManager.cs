using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class TutorialManager : MonoBehaviour
{
    public static TutorialManager Instance { get; private set; }
    public static bool BlockAds => Instance != null && (!Instance.ready || PlayerData.Instance.InTutorial);
    public TutorialView view;
    public MarketManager market;
    public GarageCarDetailsUI details;
    public ScrollRect marketScroll;

    private static PlayerData Player => PlayerData.Instance;
    private static TutorialProgress State => Player.tutorial;
    private static CarInstance Car => Player.garage.Count == 0 ? null : Player.garage[0];
    private HaggleManager Chat => details.haggleModal;
    private TMP_InputField Price => details.askingPriceInput;
    private bool ready, navigation, scrollEnabled;
    public Button garageTab, marketTab;
    public const int RepairStep = 4, BargainStep = 9, AcceptStep = 10, LastStep = 15;
    private float idle;
    private readonly Queue<(string key, string text)> notices = new();
    private float noticeUntil;
    private const int TargetPrice = 17000;

    private static readonly string[] Instructions =
    {
        "Купи, почини и продай машину.\nНачнём с первой сделки!",
        "У «Девятки» повреждён салон.\nКупи её за 12 760 ₽.",
        "Машина куплена!\nОткрой «Гараж».",
        "Нажми на карточку ВАЗ 2109,\nчтобы осмотреть машину.",
        "Почини салон за 390 ₽.\nНажми «Чинить».",
        "Ремонт займёт 5 секунд.\nУзлы можно чинить одновременно.",
        "Машина готова. Введи цену\nпо оценке рынка — 17 000 ₽.",
        "Чем выше цена, тем реже отклики.\nНажми «Продать».",
        "Один покупатель предложил 15 300 ₽.\nНажми «Поторговаться».",
        "Мягкий торг\n«Может, дороже?»",
        "Цена выросла!\nПродай за 16 200 ₽.",
        "Продано за 16 200 ₽.\nПокупка и ремонт стоили 13 150 ₽.",
        "Продажи растят репутацию.\nБонус к цене — до 10%.",
        "За следующей машиной\nвернись в «Маркет».",
        "Продажи открывают новые зоны.\nЧем дороже авто, тем выше риск.",
        "Теперь попробуй сам!\nВыбери машину на рынке."
    };

    private void Awake()
    {
        Instance = this;
        view.gameObject.SetActive(true);
        view.WaitForProfile();
        view.action.onClick.AddListener(Confirm);
        view.skip.onClick.AddListener(Skip);
        UIManager.BindNoticeDismissal(view.hint.transform.parent.gameObject, DismissNotice);
        Price.onValueChanged.AddListener(PriceChanged);
        Price.onEndEdit.AddListener(ValidatePrice);
    }

    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitUntil(() => !SaveManager.Instance || SaveManager.Instance.Loaded);
        navigation = EventSystem.current.sendNavigationEvents;
        scrollEnabled = marketScroll.enabled;
        ready = true;
        Restart();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void Restart()
    {
        notices.Clear();
        DismissNotice();
        view.upgradeDot.SetActive(false);
        view.ResetFocus();
        CloseWindows();
        UIManager.Instance.ShowMarket();
        market.GenerateMarketOffers();
        // Old builds did not block unrelated purchases. Preserve such profiles outside the guided trade.
        if (State.started && !State.finished && (Player.garage.Count > 1 || Player.totalSalesCount > 1 ||
            (Car != null && (Car.data.id != 1 || Car.buyPrice != 12760 || Car.defects.Count != 1 ||
             Car.defects[0].type != DefectType.Interior || Player.totalSalesCount > 0))))
            State.finished = true;
        if (!State.started && (Player.totalSalesCount > 0 || Player.money != 25000 || Car != null ||
            Player.actionTick > 0 || Player.diagnostLevel + Player.warehouseLevel + Player.garageLevel > 0))
            State.finished = true;
        if (State.finished) { FreePlay(); return; }

        if (!State.started) GetMetrica.Event("tutorial_start");
        State.started = true;
        Player.marketTrend = 1f;
        EventSystem.current.sendNavigationEvents = false;
        int step = Mathf.Clamp(State.step, 0, LastStep);
        if (State.flowVersion == 0)
            step = new[] { 0, 1, 4, 5, 6, 6, 9, 10, 11, 12, 14, 15 }[Mathf.Min(step, 11)];
        State.flowVersion = 1;
        // Recover older saves made between a transaction and its UI change.
        if (Player.totalSalesCount > 0) step = Mathf.Max(11, step);
        else if (Car == null) step = Mathf.Min(step, 1);
        else if (Car.defects.TrueForAll(d => d.isFixed)) step = Mathf.Clamp(step, 6, 10);
        else if (RepairManager.Instance.IsRepairing(Car)) step = 5;
        else if (Car.totalRepairPaid == 390 && Car.defects.Count == 1 && Car.defects[0].type == DefectType.Interior)
        {
            var salon = Car.defects[0];
            salon.isRepairing = true;
            salon.repairSecondsRemaining = salon.repairDurationSeconds = 5f;
            RepairManager.Instance.ResumeJobs();
            step = 5;
        }
        else step = Mathf.Clamp(step, 2, 4);
        if (step >= 3 && step <= 13) UIManager.Instance.ShowGarage();
        if (step >= 4 && step <= 10)
        {
            details.Open(Car, true);
            Price.SetTextWithoutNotify(step >= 8 ? "17000" : State.price ?? "");
            if (step == 8) details.saleSetupPanel.Open(Car, TutorialListing());
            if (step == 9 || step == 10) Chat.Open(Car, TutorialListing(step == 10).buyers[0]);
        }
        Show(step, true);
    }

    private void CloseWindows()
    {
        Chat.Close();
        details.saleSetupPanel.Close();
        details.Close();
    }

    public static SaleListingData TutorialListing(bool raised = false)
    {
        var listing = new SaleListingData { initialized = true, askingPrice = TargetPrice, fairValue = TargetPrice };
        var buyer = HaggleManager.CreateSession(Car, TargetPrice, BuyerPersonality.Regular);
        buyer.responded = true;
        buyer.currentOffer = raised ? 16200 : 15300;
        buyer.maxAcceptablePrice = 16200;
        if (raised) buyer.patienceLeft--;
        listing.buyers.Add(buyer);
        return listing;
    }

    private bool CorrectPrice => int.TryParse(Price.text, out int value) && value == TargetPrice;

    private void Update()
    {
        if (!ready) return;
        if (State.finished) { UpdateNotices(); return; }
        idle += Time.unscaledDeltaTime;
        State.elapsed += Time.unscaledDeltaTime;
        if (idle >= 20f && !State.idleReported)
        {
            State.idleReported = true;
            GetMetrica.Event("tutorial_idle", "step", State.step.ToString());
        }
        switch (State.step)
        {
            case 1 when Car != null: Show(2); break;
            case 2 when UIManager.Instance.panelGarage.activeInHierarchy: Show(3); break;
            case 3 when details.isActiveAndEnabled: Show(4); break;
            case 4 when RepairManager.Instance.IsRepairing(Car): Show(5); break;
            case 5:
                var defect = Car.defects[0];
                view.Repair(RepairManager.Instance.Progress(defect), defect.repairSecondsRemaining);
                if (defect.isFixed) Show(6);
                break;
            case 6 when CorrectPrice: Show(7); break;
            case 7 when details.saleSetupPanel.isActiveAndEnabled: Show(8); break;
            case 7 when !CorrectPrice: Show(6); break;
            case 8 when Chat.isActiveAndEnabled: Show(9); break;
            case 9 when Chat.CurrentOffer == 16200: Show(10); break;
            case 13 when UIManager.Instance.panelMarket.activeInHierarchy: Show(14); break;
        }
    }

    private void LateUpdate()
    {
        if (ready && !State.finished) view.Position(idle);
    }

    private void RecordStep()
    {
        YG.YG2.MetricaSend("tutorial_step", new Dictionary<string, object>
        {
            { "step", State.step }, { "seconds", Mathf.RoundToInt(State.elapsed) }, { "idle", State.idleReported ? 1 : 0 }
        });
        State.elapsed = 0;
        State.idleReported = false;
    }

    private void Show(int step, bool restoring = false)
    {
        if (!restoring) RecordStep();
        idle = 0;
        State.step = step;
        view.ResetFocus();
        view.gameObject.SetActive(true);
        if (step != 6 && step != 7) EventSystem.current.SetSelectedGameObject(null);
        RectTransform focus = null, clickable = null;
        switch (step)
        {
            case 1:
                marketScroll.StopMovement();
                marketScroll.enabled = false;
                var card = market.GenerateTutorialOffer();
                focus = (RectTransform)card.transform;
                clickable = (RectTransform)card.buyButton.transform;
                break;
            case 2:
                focus = clickable = (RectTransform)garageTab.transform;
                break;
            case 3:
                var slot = GarageManager.Instance.slotsContainer.GetComponentInChildren<GarageSlotUI>();
                focus = clickable = (RectTransform)slot.btnOpenDetails.transform;
                break;
            case 4:
            case 5:
                var row = details.defectsContainer.GetComponentInChildren<RepairRowController>();
                if (step == 4) clickable = (RectTransform)row.GetComponentInChildren<Button>().transform;
                focus = (RectTransform)row.transform;
                break;
            case 6:
                focus = clickable = (RectTransform)Price.transform;
                break;
            case 7:
                focus = clickable = (RectTransform)details.btnHaggle.transform;
                break;
            case 8:
                clickable = (RectTransform)details.saleSetupPanel.buyerButtons[0].transform;
                focus = (RectTransform)clickable.parent;
                break;
            case 9:
            case 10:
                focus = (RectTransform)Chat.transform;
                clickable = (RectTransform)(step == 9 ? Chat.btnSoft : Chat.btnAccept).transform;
                break;
            case 12:
                focus = UIManager.Instance.textReputation.rectTransform;
                break;
            case 13:
                focus = clickable = (RectTransform)marketTab.transform;
                break;
            case 14:
                focus = market.cardsContainer.GetComponentInChildren<MarketCardUI>().textCondition.rectTransform;
                break;
        }
        view.Display(step, Instructions[step], focus, clickable);
        view.shade.alternate = step == 6 ? (RectTransform)details.btnHaggle.transform :
            step == 7 ? (RectTransform)Price.transform : null;
        SaveManager.Instance?.SaveAll();
    }

    private void PriceChanged(string value)
    {
        if (!Player.InTutorial || State.step < 6 || State.step > 7) return;
        idle = 0;
        State.price = value;
        view.PriceFeedback(null);
    }

    private void ValidatePrice(string value)
    {
        if (Player.InTutorial && State.step == 6 && !CorrectPrice)
            view.PriceFeedback(int.TryParse(value, out int ask) ?
                (ask > TargetPrice ? "Слишком дорого. Введи 17 000 ₽." : "Слишком дёшево. Введи 17 000 ₽.") : "Введи 17 000 ₽.");
    }

    public bool CanPublish()
    {
        if (CorrectPrice && (State.step == 6 || State.step == 7))
        {
            if (State.step == 6) Show(7);
            return true;
        }
        ValidatePrice(Price.text);
        return false;
    }

    private void Confirm()
    {
        if (!ready || !Player.InTutorial) return;
        switch (State.step)
        {
            case 0: case 11: case 12: case 14: Show(State.step + 1); break;
            case LastStep: Finish(false); break;
        }
    }

    public void OnTutorialSaleAccepted()
    {
        if (Player.InTutorial && State.step == AcceptStep) Show(11);
    }

    private void Skip()
    {
        if (ready && Player.InTutorial) Finish(true);
    }

    private void Finish(bool skipped)
    {
        RecordStep();
        GetMetrica.Event(skipped ? "tutorial_skip" : "tutorial_complete", "step", State.step.ToString());
        State.finished = true;
        view.ResetFocus();
        CloseWindows();
        Price.SetTextWithoutNotify("");
        details.ResetSuggestedPrice();
        UIManager.Instance.ShowMarket();
        if (skipped || market.cardsContainer.childCount == 0) market.GenerateMarketOffers();
        if (skipped && Car != null) UIManager.Instance.ShowGarage();
        FreePlay();
    }

    private void FreePlay()
    {
        view.gameObject.SetActive(false);
        EventSystem.current.sendNavigationEvents = navigation;
        marketScroll.enabled = scrollEnabled;
        string today = System.DateTime.Now.ToString("yyyyMMdd");
        if (!string.IsNullOrEmpty(State.lastVisit) && State.lastVisit != today && RetentionManager.Instance.DailyReady)
            ShowHintOnce("return", "С возвращением! Забери награду дня.");
        State.lastVisit = today;
        UIManager.Instance.UpdateTopBar();
        if (RetentionManager.Instance.ReadyMissionsCount > 0)
            ShowHintOnce("first-mission", "Миссия выполнена! Нажми «Забрать».");
        SaveManager.Instance?.SaveAll();
    }

    public bool ShowHintOnce(string key, string message)
    {
        if (!ready || !State.finished || State.hints.Contains(key)) return false;
        foreach (var n in notices) if (n.key == key) return false;
        notices.Enqueue((key, message));
        return true;
    }

    public void Notify(string message)
    {
        if (ready && State.finished) notices.Enqueue((null, message));
    }

    public void CheckUpgrades()
    {
        if (!ready || !State.finished) return;
        bool affordable = Player.money >= 15000 && !State.upgradeSeen && Player.diagnostLevel + Player.garageLevel + Player.warehouseLevel == 0;
        view.upgradeDot.SetActive(affordable);
        if (affordable) ShowHintOnce("upgrade-affordable", "Хватает на улучшение! Диагност показывает дефекты, Склад удешевляет ремонт, Гараж даёт слоты.");
    }

    private void DismissNotice()
    {
        noticeUntil = 0;
        view.hint.transform.parent.gameObject.SetActive(false);
    }

    private void UpdateNotices()
    {
        if (Time.unscaledTime < noticeUntil) return;
        if (notices.Count == 0)
        {
            if (view.hint.transform.parent.gameObject.activeSelf) view.hint.transform.parent.gameObject.SetActive(false);
            return;
        }
        var next = notices.Dequeue();
        if (next.key == "no-garage-slot" && Player.garage.Count < Player.MaxGarageSlots) return;
        if (next.key == "upgrade-affordable" && !view.upgradeDot.activeSelf) return;
        if (next.key == "first-mission" && RetentionManager.Instance.ReadyMissionsCount == 0) return;
        if (next.key != null)
        {
            State.hints.Add(next.key);
            SaveManager.Instance?.SaveAll();
        }
        view.ShowNotice(next.text);
        noticeUntil = Time.unscaledTime + 5f;
    }
}
