using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// ───────────────────────── Модель торга (BALANCE.md, раздел 12.1) ─────────────────────────

// Личность покупателя. Имена без транслита.
public enum BuyerPersonality
{
    Stingy,     // Прижимистый
    Regular,    // Обычный
    Generous,   // Щедрый
    Impatient,  // Нетерпеливый
    Haggler     // Торгаш
}

// Результат одной реплики торга.
public enum HaggleMoveResult
{
    Success,     // Покупатель поднял цену
    Fail,        // Отказ, но покупатель остался
    BuyerLeft,   // Покупатель обиделся и ушёл
    NoPatience   // Не хватает терпения на реплику
}

// Состояние одной сессии торга с покупателем.
[System.Serializable]
public class HaggleSession
{
    public BuyerPersonality personality;
    public string buyerName;
    public float startMultMin;   // Нижняя граница стартового предложения, × от справедливой цены
    public float startMultMax;   // Верхняя граница стартового предложения, × от справедливой цены
    public float ceilingMult;    // Потолок цены, × от справедливой цены
    public float successChance;  // Базовый шанс успеха торга
    public int patienceMax;      // Максимум терпения
    public int patienceLeft;     // Остаток терпения
    public int fairValue;        // V по формуле нового баланса
    public int failedHaggles;
    public int currentOffer;     // Текущее предложение покупателя
    public int askingPrice;
    public int maxAcceptablePrice;
    public float responseChance;
    public bool responded;
    public bool finished;        // Покупатель ушёл / сделка закрыта
}

// ───────────────────────── Модалка чата с покупателем (BALANCE.md, раздел 12.1) ─────────────────────────

// UI собран в сцене (Modal_Haggle), скрипт только наполняет тексты и обрабатывает кнопки.
// Модалка выключена в сцене (как Modal_CarDetails), открывается через Open(car).
public class HaggleManager : MonoBehaviour
{
    public static HaggleManager Instance { get; private set; }

    [Header("Тексты")]
    public TextMeshProUGUI textTitle;     // "Покупатель: <личность>"
    public TextMeshProUGUI textOffer;     // Текущее предложение
    public TextMeshProUGUI textPatience;  // Терпение
    public TextMeshProUGUI textChat;      // Лента сообщений
    public TextMeshProUGUI textInfo;      // Инфо / ожидание нового покупателя

    [Header("Кнопки")]
    public Button btnSoft;    // Мягкий торг — 1 терпение
    public Button btnHard;    // Агрессивный торг — 2 терпения, шанс ниже на 20 п.п.
    public Button btnAccept;  // Продать по текущему предложению
    public Button btnLeave;   // Уйти
    public Button btnClose;   // Закрыть модалку

    private readonly List<string> _messages = new List<string>();
    private HaggleSession _session;
    private CarInstance _currentCar;
    public Button btnSoftPublic => btnSoft;
    public Button btnAcceptPublic => btnAccept;
    public int CurrentOffer => _session != null ? _session.currentOffer : 0;

    private void Awake()
    {
        Instance = this;

        // Подписываем кнопки один раз. Awake сработает при первом включении модалки.
        if (btnSoft != null) btnSoft.onClick.AddListener(() => OnHaggle(false));
        if (btnHard != null) btnHard.onClick.AddListener(() => OnHaggle(true));
        if (btnAccept != null) btnAccept.onClick.AddListener(OnAccept);
        if (btnLeave != null) btnLeave.onClick.AddListener(OnLeave);
        if (btnClose != null) btnClose.onClick.AddListener(Close);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // Открыть окно торга для конкретной машины.
    public void Open(CarInstance car)
    {
        int ask = PlayerData.Instance.CalculateSellPrice(car);
        Open(car, ask);
    }

    public void Open(CarInstance car, int askingPrice)
    {
        Open(car, CreateSession(car, askingPrice));
    }

    public void Open(CarInstance car, HaggleSession session)
    {
        _currentCar = car;
        _messages.Clear();
        _session = session;

        PlayerData.Instance.lastHaggleSessionTick = PlayerData.Instance.actionTick;
        if (_session == null) return;
        transform.SetAsLastSibling();

        if (!_session.responded)
        {
            textTitle.text = "Покупатели не откликнулись";
            textOffer.text = $"Ваша цена: {_session.askingPrice:N0} ₽";
            textPatience.text = "";
            textChat.text = "";
            textInfo.text = _session.askingPrice > _session.fairValue * 2
                ? "Цена выше двойной справедливой стоимости. Снизьте цену объявления."
                : "На эту цену не пришёл отклик. Попробуйте снизить цену.";
            SetActionButtons(false, false, false);
            gameObject.SetActive(true);
            return;
        }

        int initialOffer = PlayerData.Instance.InTutorial ? 15300 : _session.currentOffer;
        AddMessage($"{_session.buyerName} покупатель: Здравствуйте! Заберу за {initialOffer:N0} ₽.");
        if (_session.currentOffer != initialOffer)
        {
            AddMessage("Вы: Может, дороже?");
            AddMessage($"{_session.buyerName}: Ладно, {_session.currentOffer:N0} ₽.");
        }
        textInfo.text = $"В объявлении: {_session.askingPrice:N0} ₽";
        Refresh();
        gameObject.SetActive(true);
    }

    public void Close()
    {
        gameObject.SetActive(false);
    }

    private void AddMessage(string msg)
    {
        _messages.Add(msg);
        // Держим последние 6 сообщений, чтобы влезало в окошко.
        while (_messages.Count > 6) _messages.RemoveAt(0);
    }

    private void Refresh()
    {
        if (_session == null) return;

        textTitle.text = $"Покупатель: {_session.buyerName}";
        textOffer.text = $"Текущее предложение: {_session.currentOffer:N0} ₽";
        textPatience.text = $"Терпение: {_session.patienceLeft}/{_session.patienceMax}";
        textChat.text = string.Join("\n", _messages);

        bool alive = !_session.finished;
        bool canSoft = alive && _session.patienceLeft >= 1; // мягкой реплике нужно 1 терпение
        bool canHard = alive && _session.patienceLeft >= 2; // агрессивной — 2 терпения
        SetActionButtons(canSoft, canHard, alive);
    }

    private void SetActionButtons(bool soft, bool hard, bool accept)
    {
        if (btnSoft != null) btnSoft.interactable = soft;
        if (btnHard != null) btnHard.interactable = hard;
        if (btnAccept != null)
        {
            btnAccept.interactable = accept;
            var label = btnAccept.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null)
                label.text = _session != null ? $"Продать за {_session.currentOffer:N0} ₽" : "Продать";
        }
    }

    private void OnHaggle(bool aggressive)
    {
        if (_session == null || _session.finished) return;

        AddMessage($"Вы: {(aggressive ? "Маловато, подумай" : "Может, дороже?")}");

        bool tutorialTrade = PlayerData.Instance.tutorialStarted && !PlayerData.Instance.tutorialFinished
            && PlayerData.Instance.tutorialStep == TutorialManager.BargainStep && !aggressive;
        if (tutorialTrade)
        {
            _session.currentOffer = 16200;
            _session.patienceLeft--;
            AddMessage($"{_session.buyerName}: Ладно, {_session.currentOffer:N0} ₽.");
            Refresh();
            return;
        }

        var result = Haggle(_session, aggressive);
        switch (result)
        {
            case HaggleMoveResult.Success:
                AddMessage($"{_session.buyerName}: Ладно, {_session.currentOffer:N0} ₽.");
                break;
            case HaggleMoveResult.Fail:
                AddMessage($"{_session.buyerName}: Больше не могу, это моё последнее слово.");
                break;
            case HaggleMoveResult.BuyerLeft:
                AddMessage($"{_session.buyerName}: Всё, я передумал. Уехал.");
                textInfo.text = _session.patienceLeft <= 0 ? $"{_session.buyerName} потерял терпение и ушёл." : $"{_session.buyerName} ушёл.";
                break;
        }

        Refresh();
    }

    private void OnAccept()
    {
        if (_session == null || _session.finished) return;

        // BALANCE.md, 12.3: перед завершением сделки возможен сюрприз — срез цены на 8–18%.
        bool tutorial = PlayerData.Instance.tutorialStarted && !PlayerData.Instance.tutorialFinished;
        if (tutorial && PlayerData.Instance.tutorialStep != TutorialManager.AcceptStep) return;
        float cut = 0f;
        int finalPrice = tutorial ? _session.currentOffer : ApplySurprise(_session.currentOffer, out cut);
        if (cut > 0f)
            TutorialManager.Instance?.Notify($"Покупатель нашёл скрытый дефект: цена −{Mathf.RoundToInt(cut * 100)}%.");

        _session.finished = true;
        CompleteSale(finalPrice);
    }

    private void OnLeave()
    {
        if (_session != null) _session.finished = true;
        Close();
    }

    private void CompleteSale(int finalPrice)
    {
        int reputationBefore = PlayerData.Instance.ReputationLevel;
        if (finalPrice - _currentCar.buyPrice - _currentCar.totalRepairPaid < 0)
            TutorialManager.Instance?.ShowHintOnce("first-sale-loss", "Минус бывает: машина оказалась хуже, чем казалось. Диагност снижает такой риск.");
        PlayerData.Instance.money += finalPrice;
        PlayerData.Instance.totalSalesCount++;
        if (PlayerData.Instance.ReputationLevel > reputationBefore)
            TutorialManager.Instance?.ShowHintOnce("reputation-level-" + PlayerData.Instance.ReputationLevel, $"Репутация выросла! Теперь цена продажи выше на {Mathf.RoundToInt(PlayerData.Instance.ReputationBonus * 100f)}%.");
        RepairManager.Instance?.CancelForCar(_currentCar);
        PlayerData.Instance.garage.Remove(_currentCar);

        // Продажа через покупателя двигает миссии и дневную выручку.
        RetentionManager.Instance?.OnCarSold(_currentCar, finalPrice, true, _session.fairValue);
        PlayerData.Instance.TickWorld(); // двигает тренд и стоянку (BALANCE.md, 12.2/12.4)
        UIManager.Instance?.UpdateTopBar();

        // Закрываем окно осмотра машины и обновляем гараж.
        GarageManager.Instance?.carDetailsModal?.Close();
        GarageManager.Instance?.RefreshGarage();

        Debug.Log($"Сделка с покупателем: {_currentCar.data.carName} за {finalPrice:N0} ₽");
        Close();

        SaveManager.Instance?.SaveAll();
        TutorialManager.Instance?.OnTutorialSaleAccepted();
    }

    // ───────────────────────── Логика торга (BALANCE.md, раздел 12.1) ─────────────────────────

    // Новая сессия: случайная личность покупателя, стартовое предложение, потолок, терпение, шанс.
    public static HaggleSession CreateSession(CarInstance car)
    {
        return CreateSession(car, PlayerData.Instance.CalculateSellPrice(car));
    }

    public static HaggleSession CreateSession(CarInstance car, int askingPrice)
    {
        return CreateSession(car, askingPrice, (BuyerPersonality)Random.Range(0, 5));
    }

    public static HaggleSession CreateSession(CarInstance car, int askingPrice, BuyerPersonality personality)
    {
        var s = new HaggleSession
        {
            personality = personality,
            fairValue = PlayerData.Instance.CalculateSellPrice(car)
        };

        switch (s.personality)
        {
            // BALANCE.md, 12.1: старт ×0.70–0.82, потолок ×0.88, терпение 2, шанс успеха 48%.
            case BuyerPersonality.Stingy:
                s.buyerName = "Прижимистый";
                s.startMultMin = 0.70f; s.startMultMax = 0.82f;
                s.ceilingMult = 0.88f; s.successChance = 0.48f; s.patienceMax = 2;
                break;

            // BALANCE.md, 12.1: старт ×0.88–0.98, потолок ×1.02, терпение 3, шанс успеха 62%.
            case BuyerPersonality.Regular:
                s.buyerName = "Обычный";
                s.startMultMin = 0.88f; s.startMultMax = 0.98f;
                s.ceilingMult = 1.02f; s.successChance = 0.62f; s.patienceMax = 3;
                break;

            // BALANCE.md, 12.1: старт ×0.98–1.08, потолок ×1.15, терпение 3, шанс успеха 78%.
            case BuyerPersonality.Generous:
                s.buyerName = "Щедрый";
                s.startMultMin = 0.98f; s.startMultMax = 1.08f;
                s.ceilingMult = 1.15f; s.successChance = 0.78f; s.patienceMax = 3;
                break;

            // BALANCE.md, 12.1: старт ×0.82–0.96, потолок ×0.98, терпение 2, шанс успеха 42%.
            case BuyerPersonality.Impatient:
                s.buyerName = "Нетерпеливый";
                s.startMultMin = 0.82f; s.startMultMax = 0.96f;
                s.ceilingMult = 0.98f; s.successChance = 0.42f; s.patienceMax = 2;
                break;

            // BALANCE.md, 12.1: старт ×0.78–0.92, потолок ×1.10, терпение 4, шанс успеха 72%.
            default: // BuyerPersonality.Haggler
                s.buyerName = "Торгаш";
                s.startMultMin = 0.78f; s.startMultMax = 0.92f;
                s.ceilingMult = 1.10f; s.successChance = 0.72f; s.patienceMax = 4;
                break;
        }

        s.patienceLeft = s.patienceMax;
        int quickSaleFloor = PlayerData.Instance.CalculateAsIsPrice(car);
        int balanceFloor = PlayerData.RoundPrice(quickSaleFloor * 1.05f);
        s.askingPrice = askingPrice;
        s.maxAcceptablePrice = Mathf.Min(askingPrice, PlayerData.RoundPrice(s.fairValue * s.ceilingMult));
        float ratio = s.fairValue > 0 ? (float)askingPrice / s.fairValue : float.MaxValue;
        float responseChance = askingPrice <= 2f * s.fairValue
            ? Mathf.Clamp(0.95f - 0.9f * (ratio - 1f), 0.05f, 0.95f) : 0f;
        s.responseChance = responseChance;
        s.responded = s.maxAcceptablePrice >= balanceFloor && Random.value < responseChance;
        int offer = PlayerData.RoundPrice(s.fairValue * Random.Range(s.startMultMin, s.startMultMax));
        s.currentOffer = Mathf.Min(s.maxAcceptablePrice, Mathf.Max(balanceFloor, offer));
        return s;
    }

    // Одна реплика торга (BALANCE.md, 12.1).
    // Мягкий торг «Может, дороже?» — 1 терпение.
    // Агрессивный «Маловато, подумай» — 2 терпения, шанс ниже на 20 п.п. (минимум 15%),
    // и 35% шанс, что покупатель уйдёт сразу при неудаче.
    public static HaggleMoveResult Haggle(HaggleSession s, bool aggressive)
    {
        if (s.finished) return HaggleMoveResult.BuyerLeft;

        int cost = aggressive ? 2 : 1;
        if (s.patienceLeft < cost) return HaggleMoveResult.NoPatience;

        s.patienceLeft -= cost;

        float chance = s.successChance - s.failedHaggles * 0.20f - (aggressive ? 0.20f : 0f);
        chance = Mathf.Max(0.15f, chance); // BALANCE.md, 12.1: минимальный шанс успеха 15%.

        if (Random.value < chance)
        {
            int ceiling = s.maxAcceptablePrice > 0 ? s.maxAcceptablePrice : PlayerData.RoundPrice(s.fairValue * s.ceilingMult);
            s.currentOffer = PlayerData.RoundPrice(Mathf.Lerp(s.currentOffer, ceiling, 0.5f));
            if (s.currentOffer > ceiling) s.currentOffer = ceiling; // не поднимаем выше потолка
            return HaggleMoveResult.Success;
        }

        s.failedHaggles++;

        // Неудача: агрессивный торг с шансом 35% заставляет покупателя уйти сразу.
        if (aggressive && Random.value < 0.35f)
        {
            s.finished = true;
            return HaggleMoveResult.BuyerLeft;
        }

        // Кончилось терпение — покупатель уходит.
        if (s.patienceLeft <= 0)
        {
            s.finished = true;
            return HaggleMoveResult.BuyerLeft;
        }

        return HaggleMoveResult.Fail;
    }

    // Сюрприз на сделке (BALANCE.md, 12.3): срез цены 8–18%. Шанс зависит от уровня Диагноста.
    public static int ApplySurprise(int price, out float cutPct)
    {
        cutPct = 0f;
        if (Random.value < PlayerData.Instance.SurpriseChance)
        {
            cutPct = Random.Range(0.08f, 0.18f);
            return PlayerData.RoundPrice(price * (1f - cutPct));
        }
        return price;
    }
}
