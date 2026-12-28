using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class TutorialView : MonoBehaviour
{
    public TutorialShade shade;
    public RectTransform card, frame, arrow, hand, progress, repairTrack, repairFill;
    public TextMeshProUGUI stepLabel, instruction, extra, actionLabel, timer, hint;
    public Button action, skip;
    public GameObject upgradeDot;
    private RectTransform focus;
    private float uiScale;
    private RectTransform Root => (RectTransform)transform;
    private readonly Vector3[] corners = new Vector3[4];
    private int step;
    private Vector2 lastSize;
    private float cardHeight;
    private static readonly Color Gold = new Color32(255, 190, 76, 255);

    public void WaitForProfile()
    {
        shade.SetWindow(default);
        card.gameObject.SetActive(false);
        frame.gameObject.SetActive(false);
        hand.gameObject.SetActive(false);
        arrow.gameObject.SetActive(false);
    }

    public void ResetFocus()
    {
        focus = null;
        shade.alternate = shade.passThrough = null;
    }

    public void Display(int number, string text, RectTransform target, RectTransform button)
    {
        step = number;
        focus = target;
        shade.passThrough = button;
        action.transform.localScale = Vector3.one;
        card.gameObject.SetActive(true);
        stepLabel.text = step == 0 ? "Первая сделка" : $"Шаг {step} из {TutorialManager.LastStep}";
        instruction.text = text;
        action.gameObject.SetActive(step == 0 || step == 11 || step == 12 || step >= 14);
        actionLabel.text = step switch { 0 => "Начать", 11 => "Дальше", 15 => "Готово", _ => "Понятно" };
        skip.gameObject.SetActive(step < 15);
        progress.anchorMax = new Vector2((float)step / TutorialManager.LastStep, 1f);
        extra.color = step == 11 ? new Color32(113, 231, 142, 255) : Gold;
        extra.text = step switch
        {
            11 => "+3 050 ₽",
            14 => "Эконом  ·  Бюджет  ·  Средний класс\nПремиум  ·  Суперкары",
            _ => ""
        };
        extra.gameObject.SetActive(extra.text.Length > 0);
        repairTrack.gameObject.SetActive(step == 5);
        if (step == 5) Repair(0f, 5f);
        lastSize = Vector2.zero;
        Canvas.ForceUpdateCanvases();
        Position(0f);
    }

    public void PriceFeedback(string warning)
    {
        extra.gameObject.SetActive(!string.IsNullOrEmpty(warning));
        extra.text = warning ?? "";
        lastSize = Vector2.zero;
        extra.color = warning == null ? Gold : new Color32(255, 135, 120, 255);
    }

    public void Repair(float fraction, float remaining)
    {
        repairFill.anchorMax = new Vector2(fraction, 1f);
        timer.SetText("{0} с", Mathf.Ceil(remaining));
    }

    private Rect Bounds(RectTransform target, float padding)
    {
        target.GetWorldCorners(corners);
        Vector2 min = Root.InverseTransformPoint(corners[0]);
        Vector2 max = Root.InverseTransformPoint(corners[2]);
        return Rect.MinMaxRect(min.x - padding, min.y - padding, max.x + padding, max.y + padding);
    }

    private static void Place(RectTransform r, float x, float y, float w, float h)
    {
        r.anchoredPosition = new Vector2(x, y);
        r.sizeDelta = new Vector2(w, h);
    }

    private void Layout(Vector2 size)
    {
        lastSize = size;
        uiScale = Root.GetComponentInParent<Canvas>().scaleFactor;
        float unit = Mathf.Clamp(16f / uiScale, 26, 40);
        bool beside = (step == 9 || step == 10) && size.x >= 1810;
        float width = Mathf.Min(size.x - 42, beside ? Mathf.Min(510,(size.x-1100)/2) : Mathf.Max(660, unit*20));
        const int lines = 2;
        float line = unit * 1.28f;
        float detailHeight = step == 5 ? 46 : extra.gameObject.activeSelf ? (step == 14 ? 2.2f : 1.2f)*line : 0;
        float buttons = action.gameObject.activeSelf ? 78 : 0;
        cardHeight = 86 + line*lines + detailHeight + buttons;
        card.sizeDelta = new Vector2(width, cardHeight);
        float top = cardHeight / 2;
        stepLabel.fontSizeMax = 25;
        skip.GetComponentInChildren<TMP_Text>(true).fontSizeMax = 24;
        actionLabel.fontSizeMax = 30;
        Place(stepLabel.rectTransform, -88, top-37, width-222, 44);
        Place((RectTransform)skip.transform, width/2-104, top-37, 178, 46);
        Place(instruction.rectTransform, 0, top-67-line*lines/2, width-36, line*lines);
        instruction.fontSizeMax = unit;
        float y = top-67-line*lines-detailHeight/2;
        Place(extra.rectTransform, 0, y, width-34, detailHeight);
        extra.fontSizeMax = step == 11 ? 36 : 28;
        Place(repairTrack, -50, y, width-175, 16);
        Place((RectTransform)action.transform, 0, -top+50, 304, 60);
    }

    public void Position(float idle)
    {
        Vector2 size = Root.rect.size;
        if (size != lastSize || !Mathf.Approximately(uiScale, instruction.canvas.scaleFactor)) Layout(size);
        bool promptAction = action.gameObject.activeSelf;
        float pulse = idle >= 8 ? .5f + .5f * Mathf.Sin(Time.unscaledTime * 5f) : 0;
        bool show = focus && focus.gameObject.activeInHierarchy;
        Rect lit = show ? Bounds(focus, 9) : default;
        bool chat = step == 9 || step == 10;
        if (step == 7 && shade.alternate) lit.yMax = Bounds(shade.alternate, 4).yMax;
        shade.SetWindow(lit);
        Rect target = shade.passThrough ? Bounds(shade.passThrough, 6) : lit;
        frame.gameObject.SetActive(show);
        arrow.gameObject.SetActive(show);
        if (show)
        {
            Place(frame, target.center.x, target.center.y, target.width + 12*pulse, target.height + 12*pulse);
            if (chat && size.x >= 1810)
            {
                card.anchoredPosition = new Vector2(lit.xMin - 30 - card.rect.width/2, target.center.y);
                arrow.anchoredPosition = new Vector2(lit.xMin - 32, target.center.y);
            }
            else
            {
                bool above = chat || lit.center.y < 0;
                float limit = Mathf.Max(0, (size.y-cardHeight)/2-18);
                float y = above ? lit.yMax + 46 + cardHeight/2 : lit.yMin - 46 - cardHeight/2;
                y = chat ? limit : Mathf.Clamp(y, -limit, limit);
                float maxX = Mathf.Max(0, (size.x-card.rect.width)/2-25);
                float x = Mathf.Clamp(target.center.x, -maxX, maxX);
                card.anchoredPosition = new Vector2(x,y);
                float tip = Mathf.Clamp(target.center.x, x-card.rect.width/2+45, x+card.rect.width/2-45);
                arrow.anchoredPosition = chat ? new Vector2(target.xMin - 18, target.center.y)
                    : new Vector2(tip,y+(above ? -1 : 1)*(cardHeight/2-3));
            }
        }
        else card.anchoredPosition = Vector2.zero;
        action.transform.localScale = Vector3.one * (1f + (promptAction ? pulse * .035f : 0f));
        hand.gameObject.SetActive(idle >= 20f && step != 5);
        if (hand.gameObject.activeSelf)
        {
            Rect button = promptAction ? Bounds((RectTransform)action.transform, 0) : target;
            float x = button.center.x + button.width * .28f;
            float y = button.yMin - 28f + 10f * Mathf.Sin(Time.unscaledTime*4f);
            hand.anchoredPosition = new Vector2(x, Mathf.Max(-size.y/2+52,y));
        }
    }

    public void ShowNotice(string message)
    {
        var panel = (RectTransform)hint.transform.parent;
        panel.sizeDelta = new Vector2(Mathf.Min(1560, Root.rect.width - 54), 152);
        hint.fontSizeMax = Mathf.Clamp(16f / hint.GetComponentInParent<Canvas>(true).scaleFactor, 34, 54);
        hint.transform.parent.SetAsLastSibling();
        hint.transform.parent.gameObject.SetActive(true);
        hint.gameObject.SetActive(true);
        hint.text = message;
    }
}
