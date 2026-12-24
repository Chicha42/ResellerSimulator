using System.Collections.Generic;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>First-deal onboarding. All tutorial visuals are authored in the Gameplay scene.</summary>
public sealed class TutorialManager : MonoBehaviour
{
    public static TutorialManager Instance { get; private set; }

    [Header("Scene-authored tutorial UI")]
    public GameObject overlay;
    public TextMeshProUGUI stepLabel;
    public TextMeshProUGUI instruction;
    public Button actionButton;
    public TextMeshProUGUI actionLabel;
    public RectTransform highlightFrame;
    public TextMeshProUGUI handHint;
    public GameObject resultPanel;
    public TextMeshProUGUI resultText;
    public Button resultContinueButton;

    private readonly Dictionary<Button, bool> _originalStates = new Dictionary<Button, bool>();
    private readonly HashSet<Button> _knownButtons = new HashSet<Button>();
    private Button _target;
    private RectTransform _targetRect;
    private int _lastStep = -100;
    private float _idleSeconds;
    private float _stepStartedAt;
    private bool _initialized;
    private bool _isLockingButtons;
    private Button _saleButton;
    private string _saleButtonOriginalLabel;
    private const string StartedKey = "wheeldealer_tutorial_started";
    private const string FinishedKey = "wheeldealer_tutorial_finished";
    private const string StepKey = "wheeldealer_tutorial_step";

    private static readonly string[] Texts =
    {
        "Покупай машины, чини и продавай дороже. Начнём с первой сделки!",
        "Это объявление: ВАЗ 2109 за 12 760 ₽. Видно один дефект — Салон. Нажми «Купить».",
        "Машина в гараже. Починим салон за 390 ₽. Нажми «Чинить».",
        "Ремонт идёт. Все дефекты чинятся одновременно.",
        "Рекомендуемая цена — 17 000 ₽. Она указана автоматически, но её можно изменить. Нажми «Продать».",
        "Цена выставлена автоматически — 17 000 ₽. В списке нажми «Поторговаться» у покупателя.",
        "Покупатель предлагает 15 300 ₽. В чате нажми «Поторговаться», чтобы поднять цену.",
        "Покупатель уступил: теперь 16 200 ₽. Нажми «Принять», чтобы закрыть сделку.",
        "Сделка закрыта: +3 050 ₽. Так и зарабатывают: купил, починил, продал дороже.",
        "Каждая продажа растит репутацию. Уровень повышает цену продажи и расширяет рынок.",
        "Зоны — классы машин по цене: Эконом, Бюджет, Средний, Премиум и Суперкары. Новые зоны открываются продажами.",
        "Дальше сам. Чем лучше состояние машины, тем она дороже. Удачи!"
    };

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
    }

    private IEnumerator Start()
    {
        // Let the save manager apply the existing profile before deciding whether onboarding applies.
        yield return null;
        yield return new WaitForSecondsRealtime(0.5f);
        var p = PlayerData.Instance;
        if (p == null) yield break;
        p.tutorialStarted = PlayerPrefs.GetInt(StartedKey, p.tutorialStarted ? 1 : 0) != 0;
        p.tutorialFinished = PlayerPrefs.GetInt(FinishedKey, p.tutorialFinished ? 1 : 0) != 0;
        p.tutorialStep = PlayerPrefs.GetInt(StepKey, p.tutorialStep);
        if (p.tutorialFinished) { SetVisible(false); _initialized = true; yield break; }

        // Existing saves are not reset into the tutorial.
        if (!p.tutorialStarted && (p.totalSalesCount > 0 || p.money != 25000 || p.garage.Count > 0
            || p.diagnostLevel > 0 || p.warehouseLevel > 0 || p.garageLevel > 0 || p.actionTick > 0))
        {
            p.tutorialFinished = true;
            SaveManager.Instance?.SaveAll();
            SetVisible(false);
            _initialized = true;
            yield break;
        }

        if (!p.tutorialStarted)
        {
            p.tutorialStarted = true;
            p.tutorialStep = 0;
            SaveManager.Instance?.SaveAll();
        }
        if (p.tutorialStep == 3 && p.garage.Count > 0)
            p.tutorialStep = p.garage[0].defects.TrueForAll(d => d.isFixed) ? 4 : 2;
        else if ((p.tutorialStep == 6 || p.tutorialStep == 7) && p.totalSalesCount >= 1 && p.garage.Count == 0)
            p.tutorialStep = 8;
        else if (p.tutorialStep == 6 || p.tutorialStep == 7)
            p.tutorialStep = 5;
        if (p.tutorialStep == 1)
        {
            OpenPanel("Panel_Market");
            FindFirstObjectByType<MarketManager>(FindObjectsInactive.Include)?.GenerateTutorialOffer();
        }
        else if (p.tutorialStep == 5 && p.garage.Count > 0)
        {
            var details = GarageManager.Instance != null ? GarageManager.Instance.carDetailsModal : null;
            if (details != null)
            {
                details.Open(p.garage[0]);
                details.btnHaggle?.onClick.Invoke();
            }
        }
        ShowStep(p.tutorialStep);
        _initialized = true;
    }

    private void Update()
    {
        var p = PlayerData.Instance;
        if (!_initialized || p == null) return;
        // SaveManager.WipeAll resets the profile but intentionally owns no tutorial fields.
        if (p.tutorialFinished && p.money == 25000 && p.totalSalesCount == 0 && p.garage.Count == 0
            && p.diagnostLevel == 0 && p.warehouseLevel == 0 && p.garageLevel == 0 && p.actionTick == 0)
        {
            p.tutorialStarted = false;
            p.tutorialFinished = false;
            p.tutorialStep = 0;
            PlayerPrefs.DeleteKey(StartedKey);
            PlayerPrefs.DeleteKey(FinishedKey);
            PlayerPrefs.DeleteKey(StepKey);
        }
        if (p.tutorialFinished) return;
        if (!p.tutorialStarted)
        {
            p.tutorialStarted = true;
            p.tutorialStep = 0;
            ShowStep(0);
            return;
        }

        _idleSeconds += Time.unscaledDeltaTime;
        if (actionButton != null && actionButton.gameObject.activeInHierarchy && _idleSeconds >= 8f)
        {
            float pulse = 1f + Mathf.Sin(Time.unscaledTime * 5f) * 0.07f;
            actionButton.transform.localScale = Vector3.one * pulse;
        }
        else if (actionButton != null) actionButton.transform.localScale = Vector3.one;
        if (highlightFrame != null)
            highlightFrame.localScale = _idleSeconds >= 8f ? Vector3.one * (1f + Mathf.Sin(Time.unscaledTime * 5f) * 0.06f) : Vector3.one;

        ApplyButtonLock();
        UpdateHighlight();
        switch (p.tutorialStep)
        {
            case 1:
                if (p.garage.Count > 0) { OpenPanel("Panel_Garage"); ShowStep(2); }
                break;
            case 2:
                if (RepairManager.Instance != null && RepairManager.Instance.IsRepairing(p.garage[0]))
                {
                    GarageManager.Instance?.carDetailsModal?.Close();
                    ShowStep(3);
                }
                break;
            case 3:
                if (p.garage.Count > 0 && p.garage[0].defects.TrueForAll(d => d.isFixed)) ShowStep(4);
                break;
            case 4:
                var details = GarageManager.Instance != null ? GarageManager.Instance.carDetailsModal : null;
                if (details != null && details.saleSetupPanel != null && details.saleSetupPanel.gameObject.activeSelf)
                    ShowStep(5);
                break;
            case 5:
                var buyerModal = FindFirstObjectByType<HaggleManager>(FindObjectsInactive.Include);
                if (buyerModal != null && buyerModal.gameObject.activeSelf) ShowStep(6);
                break;
            case 6:
                var haggle = FindFirstObjectByType<HaggleManager>(FindObjectsInactive.Include);
                if (haggle != null && haggle.gameObject.activeSelf && haggle.CurrentOffer >= 16200) ShowStep(7);
                break;
            case 7:
                if (p.totalSalesCount >= 1 && p.garage.Count == 0) ShowStep(8);
                break;
        }
    }

    public void StartTutorial()
    {
        var p = PlayerData.Instance;
        if (p == null || p.tutorialFinished) return;
        p.money = 25000;
        p.totalSalesCount = 0;
        p.marketTrend = 1f;
        p.actionTick = 0;
        p.garage.Clear();
        p.tutorialStep = 1;
        p.tutorialStarted = true;
        OpenPanel("Panel_Market");
        FindFirstObjectByType<MarketManager>(FindObjectsInactive.Include)?.GenerateTutorialOffer();
        UIManager.Instance?.UpdateTopBar();
        ShowStep(1);
        SaveManager.Instance?.SaveAll();
        Persist();
    }

    public void OnActionPressed()
    {
        _idleSeconds = 0f;
        int step = PlayerData.Instance.tutorialStep;
        if (step == 0) { StartTutorial(); return; }
        if (step == 8) { ShowStep(9); return; }
        if (step == 9) { OpenPanel("Panel_Market"); ShowStep(10); return; }
        if (step == 10) { ShowStep(11); return; }
        if (step == 11) FinishTutorial();
    }

    public void OnTutorialSaleAccepted()
    {
        if (PlayerData.Instance != null && PlayerData.Instance.tutorialStep == 7) ShowStep(8);
    }

    public void FinishTutorial()
    {
        var p = PlayerData.Instance;
        if (p == null) return;
        p.tutorialFinished = true;
        RestoreButtons();
        SetVisible(false);
        if (resultPanel != null) resultPanel.SetActive(false);
        SaveManager.Instance?.SaveAll();
        Persist();
    }

    public bool ShowHintOnce(string key, string message)
    {
        var p = PlayerData.Instance;
        if (p == null || !p.tutorialFinished) return false;
        string prefKey = "wheeldealer_hint_" + key;
        if (PlayerPrefs.GetInt(prefKey, 0) != 0) return false;
        PlayerPrefs.SetInt(prefKey, 1);
        PlayerPrefs.Save();
        TextMeshProUGUI text = null;
        foreach (var candidate in FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.name == "Text_TransactionNotice") { text = candidate; break; }
        UIManager.Instance?.ShowTemporaryNotice(text, message);
        return true;
    }

    private void ShowStep(int step)
    {
        var p = PlayerData.Instance;
        if (p == null || p.tutorialFinished) return;
        p.tutorialStep = Mathf.Clamp(step, 0, 11);
        _idleSeconds = 0f;
        if (step != _lastStep)
        {
            if (_lastStep >= 0)
            {
                float duration = Mathf.Max(0f, Time.unscaledTime - _stepStartedAt);
                PlayerPrefs.SetFloat("wheeldealer_tutorial_step_seconds_" + _lastStep, duration);
                Debug.Log($"[TutorialMetric] step={_lastStep} seconds={duration:F1}");
            }
            _lastStep = step;
            _stepStartedAt = Time.unscaledTime;
            SaveManager.Instance?.SaveAll();
            Persist();
        }
        if (resultPanel != null) resultPanel.SetActive(step == 8);
        SetVisible(true);
        if (instruction != null) instruction.text = Texts[step];
        if (stepLabel != null) stepLabel.text = step == 0 ? "Обучение" : $"Шаг {step} из 11";
        if (actionButton != null)
        {
            bool action = step == 0 || step == 8 || step == 9 || step == 10 || step == 11;
            var row = actionButton.transform.parent != null ? actionButton.transform.parent.gameObject : actionButton.gameObject;
            row.SetActive(action);
            actionButton.gameObject.SetActive(action);
            actionButton.onClick.RemoveAllListeners();
            actionButton.onClick.AddListener(OnActionPressed);
            if (actionLabel != null)
                actionLabel.text = step == 0 ? "Начать" : step == 8 ? "Дальше" : step == 11 ? "Готово" : "Понятно";
        }
        if (resultContinueButton != null && resultContinueButton != actionButton)
        {
            resultContinueButton.gameObject.SetActive(step == 8);
            resultContinueButton.onClick.RemoveAllListeners();
            resultContinueButton.onClick.AddListener(OnActionPressed);
            if (step == 8)
            {
                var label = resultContinueButton.GetComponentInChildren<TextMeshProUGUI>();
                if (label != null) label.text = "Дальше";
            }
        }
        _target = FindTarget(step);
        _targetRect = FindTargetRect(step);
        SetSaleButtonLabel(step == 4);
        ConfigurePresentation(step);
        ApplyButtonLock();
        UpdateHighlight();
    }

    private void ConfigurePresentation(int step)
    {
        if (overlay == null) return;
        bool actionStep = step >= 1 && step <= 7;
        var dim = overlay.GetComponent<UnityEngine.UI.Image>();
        if (dim != null) dim.enabled = !actionStep;

        var card = overlay.transform.Find("InstructionCard") as RectTransform;
        if (card == null) return;
        card.sizeDelta = new Vector2(actionStep ? 960f : 1080f, card.sizeDelta.y);
    }

    private Button FindTarget(int step)
    {
        if (step == 1)
        {
            var market = FindFirstObjectByType<MarketManager>(FindObjectsInactive.Include);
            var card = market != null ? market.GetComponentInChildren<MarketCardUI>(true) : null;
            return card != null ? card.buyButton : null;
        }
        if (step == 2)
        {
            var details = GarageManager.Instance != null ? GarageManager.Instance.carDetailsModal : null;
            if (details != null && details.CurrentCar == null && PlayerData.Instance.garage.Count > 0) details.Open(PlayerData.Instance.garage[0]);
            return details != null && details.defectsContainer.childCount > 0
                ? details.defectsContainer.GetChild(0).GetComponentInChildren<Button>(true) : null;
        }
        if (step == 4)
        {
            var details = GarageManager.Instance != null ? GarageManager.Instance.carDetailsModal : null;
            if (details != null && PlayerData.Instance.garage.Count > 0)
            {
                details.Open(PlayerData.Instance.garage[0]);
                details.askingPriceInput?.SetTextWithoutNotify("17000");
            }
            return details != null ? details.btnHaggle : null;
        }
        if (step == 5)
        {
            var sale = FindFirstObjectByType<SaleSetupPanelUI>(FindObjectsInactive.Include);
            return sale != null && sale.buyerButtons.Length > 0 ? sale.buyerButtons[0] : null;
        }
        if (step == 6)
        {
            var haggle = FindFirstObjectByType<HaggleManager>(FindObjectsInactive.Include);
            return haggle != null ? haggle.btnSoftPublic : null;
        }
        if (step == 7)
        {
            var haggle = FindFirstObjectByType<HaggleManager>(FindObjectsInactive.Include);
            return haggle != null ? haggle.btnAcceptPublic : null;
        }
        return null;
    }

    private void SetSaleButtonLabel(bool tutorialSale)
    {
        if (tutorialSale)
        {
            var details = GarageManager.Instance != null ? GarageManager.Instance.carDetailsModal : null;
            var button = details != null ? details.btnHaggle : null;
            var label = button != null ? button.GetComponentInChildren<TextMeshProUGUI>() : null;
            if (label == null) return;
            if (_saleButton != button)
            {
                _saleButton = button;
                _saleButtonOriginalLabel = label.text;
            }
            label.text = "Продать";
        }
        else if (_saleButton != null)
        {
            var label = _saleButton.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null && !string.IsNullOrEmpty(_saleButtonOriginalLabel)) label.text = _saleButtonOriginalLabel;
            _saleButton = null;
            _saleButtonOriginalLabel = null;
        }
    }

    private void ApplyButtonLock()
    {
        if (PlayerData.Instance == null || PlayerData.Instance.tutorialFinished || !PlayerData.Instance.tutorialStarted) return;
        bool confirmStep = PlayerData.Instance.tutorialStep == 0 || PlayerData.Instance.tutorialStep >= 8;
        if (!confirmStep)
        {
            if (_isLockingButtons)
            {
                var target = _target;
                var targetRect = _targetRect;
                RestoreButtons();
                _target = target;
                _targetRect = targetRect;
            }
            return;
        }
        _isLockingButtons = true;
        foreach (var b in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (b == null) continue;
            if (!_originalStates.ContainsKey(b)) _originalStates[b] = b.interactable;
            if (!_knownButtons.Contains(b)) { _knownButtons.Add(b); _originalStates[b] = b.interactable; }
            bool allowed = b == _target || b == actionButton || b == resultContinueButton;
            b.interactable = allowed && _originalStates[b];
        }
    }

    private void UpdateHighlight()
    {
        bool show = _targetRect != null && _targetRect.gameObject.activeInHierarchy && overlay != null && overlay.activeInHierarchy;
        if (highlightFrame != null)
        {
            highlightFrame.gameObject.SetActive(show);
            if (show)
            {
                var targetRect = _targetRect;
                var canvas = overlay.GetComponentInParent<Canvas>();
                var canvasRect = canvas != null ? canvas.transform as RectTransform : null;
                if (targetRect != null && canvasRect != null)
                {
                    var corners = new Vector3[4];
                    targetRect.GetWorldCorners(corners);
                    Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
                    Vector2 max = new Vector2(float.MinValue, float.MinValue);
                    for (int i = 0; i < 4; i++)
                    {
                        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, RectTransformUtility.WorldToScreenPoint(null, corners[i]), null, out var point);
                        min = Vector2.Min(min, point); max = Vector2.Max(max, point);
                    }
                    highlightFrame.anchorMin = highlightFrame.anchorMax = new Vector2(0.5f, 0.5f);
                    highlightFrame.anchoredPosition = (min + max) * 0.5f;
                    highlightFrame.sizeDelta = max - min + new Vector2(14f, 14f);
                    PositionInstructionCard(canvasRect, (min + max) * 0.5f);
                }
            }
        }
        if (handHint != null)
        {
            bool showHand = show && _idleSeconds >= 20f;
            handHint.gameObject.SetActive(showHand);
            if (showHand)
            {
                handHint.rectTransform.position = _targetRect.position + new Vector3(35f, -35f, 0f);
            }
        }
    }

    private void PositionInstructionCard(RectTransform canvasRect, Vector2 targetPosition)
    {
        var card = overlay != null ? overlay.transform.Find("InstructionCard") as RectTransform : null;
        if (card == null || canvasRect == null) return;
        bool placeAtBottom = targetPosition.y > 0f;
        float anchorY = placeAtBottom ? 0f : 1f;
        card.anchorMin = card.anchorMax = new Vector2(0.5f, anchorY);
        card.pivot = new Vector2(0.5f, anchorY);
        float margin = 30f;
        card.anchoredPosition = new Vector2(0f, placeAtBottom ? margin : -margin);
    }

    private void RestoreButtons()
    {
        foreach (var pair in _originalStates) if (pair.Key != null) pair.Key.interactable = pair.Value;
        _knownButtons.Clear(); _originalStates.Clear(); _target = null; _targetRect = null;
        _isLockingButtons = false;
    }

    private void SetVisible(bool value) { if (overlay != null) overlay.SetActive(value); }

    private void Persist()
    {
        var p = PlayerData.Instance;
        if (p == null) return;
        PlayerPrefs.SetInt(StartedKey, p.tutorialStarted ? 1 : 0);
        PlayerPrefs.SetInt(FinishedKey, p.tutorialFinished ? 1 : 0);
        PlayerPrefs.SetInt(StepKey, p.tutorialStep);
        PlayerPrefs.Save();
    }

    private static void OpenPanel(string panelName)
    {
        var canvas = FindFirstObjectByType<Canvas>(FindObjectsInactive.Include);
        if (canvas == null) return;
        foreach (Transform child in canvas.transform)
            if (child.name.StartsWith("Panel_")) child.gameObject.SetActive(child.name == panelName);
    }

    private RectTransform FindZoneLabel()
    {
        var card = FindFirstObjectByType<MarketCardUI>(FindObjectsInactive.Include);
        return card != null && card.textCondition != null ? card.textCondition.rectTransform : null;
    }

    private RectTransform FindTargetRect(int step)
    {
        if (step == 10) return FindZoneLabel();
        if (step == 9)
        {
            var reputation = GameObject.Find("Canvas/TopBar/Text_Reputation");
            return reputation != null ? reputation.transform as RectTransform : null;
        }
        if (_target != null) return _target.transform as RectTransform;
        if (step == 3)
        {
            var garage = GarageManager.Instance;
            var slot = garage != null && garage.slotsContainer != null ? garage.slotsContainer.GetComponentInChildren<GarageSlotUI>(true) : null;
            return slot != null && slot.conditionBarFill != null ? slot.conditionBarFill.rectTransform : null;
        }
        return null;
    }
}
