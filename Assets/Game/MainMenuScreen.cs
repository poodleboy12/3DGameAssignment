using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Title screen: a live, slowly panning view of one of the levels behind a styled logo and a
// keyboard/mouse menu. New Game -> difficulty -> Level 1. Load Game -> level 1-4 -> difficulty.
public class MainMenuScreen : MonoBehaviour
{
    private class Item
    {
        public TextMeshProUGUI text;
        public System.Action action;
        public string info;
    }

    private static readonly Color Bone = new Color(.92f, .82f, .66f);
    private RectTransform root, list;
    private TextMeshProUGUI header, info, logo, markerL, markerR;
    private Image fade;
    private readonly List<Item> items = new List<Item>();
    private readonly List<GameObject> extras = new List<GameObject>();   // page-only decorations
    private int selected;
    private System.Action back;
    private int pendingLevel = 1;
    private bool leaving;
    private Camera cam;
    private Vector3 camPos;
    private float camYaw, camPhase;

    public enum Mode { Title, Dead, Win }
    private Mode mode;

    public static void Create(Mode mode = Mode.Title)
    {
        var go = new GameObject("Infestation Menu");
        go.SetActive(false);
        go.AddComponent<MainMenuScreen>().mode = mode;
        go.SetActive(true);
    }

    private void Start()
    {
        BuildBackdrop();
        BuildUI();
        if (mode == Mode.Dead) ShowDead();
        else if (mode == Mode.Win) ShowWin();
        else ShowMain();
    }

    private static int LastLevelNumber()
    {
        string n = RunState.lastLevel ?? "Level1";
        return int.TryParse(n.Replace("Level", ""), out int v) ? Mathf.Clamp(v, 1, 4) : 1;
    }

    // ---------- live level backdrop ----------
    private void BuildBackdrop()
    {
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) l.enabled = false;
        LevelBuilder.ShowcaseLevel = mode == Mode.Dead ? LastLevelNumber() : mode == Mode.Win ? 4 : Random.Range(1, 5);
        var lb = new GameObject("Menu Backdrop").AddComponent<LevelBuilder>();
        cam = Camera.main;
        if (cam == null) cam = new GameObject("Menu Camera").AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.fieldOfView = 70;
        camPos = lb.SpawnPoint + Vector3.up * 1.7f;
        // look down the longest open line from the start point
        float best = -1;
        foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
        {
            Vector3 dir = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            float run = 0;
            for (int i = 1; i < 14 && lb.IsOpen(camPos + dir * LevelBuilder.Cell * i); i++) run = i;
            if (run > best) { best = run; camYaw = yaw; }
        }
    }

    private void Update()
    {
        if (cam != null)
        {
            camPhase += Time.deltaTime;
            cam.transform.position = camPos + new Vector3(0, Mathf.Sin(camPhase * .6f) * .06f, 0);
            cam.transform.rotation = Quaternion.Euler(4 + Mathf.Sin(camPhase * .23f) * 3, camYaw + Mathf.Sin(camPhase * .11f) * 32, 0);
        }
        if (logo != null) logo.alpha = Random.value < .015f ? .55f : Mathf.MoveTowards(logo.alpha, 1, Time.deltaTime * 4);   // faulty-sign flicker
        if (markerL != null)
        {
            float pulse = .6f + .4f * Mathf.Sin(Time.time * 6);
            markerL.alpha = markerR.alpha = pulse;
        }
        if (leaving || items.Count == 0) return;
        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) Select((selected + 1) % items.Count, true);
        if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) Select((selected + items.Count - 1) % items.Count, true);
        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) Activate(selected);
        if ((kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame) && back != null) { Sfx.Ui(Sound.MenuMove, .8f, .8f); back(); }
    }

    // ---------- UI construction ----------
    private RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = anchor;
        r.anchoredPosition = pos; r.sizeDelta = size;
        return r;
    }

    private TextMeshProUGUI Label(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, float fontSize, Color c)
    {
        var t = Rect(name, parent, anchor, pos, size).gameObject.AddComponent<TextMeshProUGUI>();
        t.fontSize = fontSize; t.color = c; t.alignment = TextAlignmentOptions.Center;
        t.fontStyle = FontStyles.Bold; t.textWrappingMode = TextWrappingModes.NoWrap; t.raycastTarget = false;
        return t;
    }

    private static Texture2D Vignette()
    {
        const int S = 128;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x - S / 2f) / (S / 2f), dy = (y - S / 2f) / (S / 2f);
                float a = Mathf.Clamp01(.25f + Mathf.Pow(Mathf.Sqrt(dx * dx * .8f + dy * dy), 2.2f) * .7f);
                a = Mathf.Max(a, Mathf.Clamp01((.35f - y / (float)S) * 2.4f));      // darker band at the bottom for the footer
                px[y * S + x] = new Color32(0, 0, 0, (byte)(a * 255));
            }
        tex.SetPixels32(px); tex.Apply();
        return tex;
    }

    private void HazardBar(Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var img = Rect("Hazard Bar", parent, anchor, pos, size).gameObject.AddComponent<RawImage>();
        img.texture = Fx.Tex("Hazard");
        img.uvRect = new Rect(0, 0, size.x / size.y / 2, .5f);
        img.color = new Color(1, 1, 1, .9f);
        img.raycastTarget = false;
    }

    private void BuildUI()
    {
        var canvasGo = new GameObject("Menu Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 50;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1280, 720); scaler.matchWidthOrHeight = .5f;
        root = (RectTransform)canvasGo.transform;
        if (FindFirstObjectByType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));

        var vig = Rect("Vignette", root, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
        vig.anchorMin = Vector2.zero; vig.anchorMax = Vector2.one;
        var vigImg = vig.gameObject.AddComponent<RawImage>(); vigImg.texture = Vignette(); vigImg.raycastTarget = false;
        if (mode != Mode.Title)
        {
            // tint the whole backdrop: blood red when you die, warm gold when you win
            var tint = Rect("Tint", root, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
            tint.rectTransform.anchorMin = Vector2.zero; tint.rectTransform.anchorMax = Vector2.one;
            tint.color = mode == Mode.Dead ? new Color(.45f, 0, 0, .38f) : new Color(.35f, .22f, 0, .25f);
            tint.raycastTarget = false;
            tint.transform.SetSiblingIndex(0);
        }

        // logo: drop shadow + gradient letters with a dark outline, hazard bars and a tag line
        var shadow = Label("Logo Shadow", root, new Vector2(.5f, 1), new Vector2(6, -132), new Vector2(1100, 140), 112, new Color(0, 0, 0, .75f));
        string title = mode == Mode.Dead ? "YOU DIED" : mode == Mode.Win ? "YOU WIN" : "INFESTATION";
        shadow.text = title; shadow.characterSpacing = 6;
        shadow.fontMaterial.SetFloat(ShaderUtilities.ID_FaceDilate, .35f);
        logo = Label("Logo", root, new Vector2(.5f, 1), new Vector2(0, -126), new Vector2(1100, 140), 112, Color.white);
        logo.text = title; logo.characterSpacing = 6;
        logo.enableVertexGradient = true;
        logo.colorGradient = mode == Mode.Dead
            ? new VertexGradient(new Color(1f, .35f, .25f), new Color(1f, .35f, .25f), new Color(.45f, 0, 0), new Color(.35f, 0, 0))
            : mode == Mode.Win
            ? new VertexGradient(new Color(1f, 1f, .75f), new Color(1f, 1f, .75f), new Color(1f, .62f, .1f), new Color(.9f, .5f, .05f))
            : new VertexGradient(new Color(1f, .9f, .45f), new Color(1f, .9f, .45f), new Color(.78f, .1f, .03f), new Color(.6f, .05f, .02f));
        logo.outlineWidth = .16f; logo.outlineColor = new Color32(40, 6, 2, 255);
        logo.fontMaterial.SetFloat(ShaderUtilities.ID_FaceDilate, .35f);       // thicker, heavier letters
        HazardBar(root, new Vector2(.5f, 1), new Vector2(-360, -205), new Vector2(240, 12));
        HazardBar(root, new Vector2(.5f, 1), new Vector2(360, -205), new Vector2(240, 12));
        var tag = Label("Tag", root, new Vector2(.5f, 1), new Vector2(0, -205), new Vector2(460, 30), 20, Bone);
        tag.text = mode == Mode.Dead ? "THE  INFESTATION  SPREADS" : mode == Mode.Win ? "INFESTATION  CONTAINED" : "CONTAINMENT  FAILURE";
        tag.characterSpacing = 14;

        header = Label("Header", root, new Vector2(.5f, .5f), new Vector2(0, 92), new Vector2(800, 40), 26, Bone);
        header.characterSpacing = 10;
        list = Rect("Items", root, new Vector2(.5f, .5f), new Vector2(0, 40), new Vector2(900, 10));
        info = Label("Info", root, new Vector2(.5f, 0), new Vector2(0, 92), new Vector2(1100, 34), 20, new Color(1f, .78f, .6f));
        markerL = Label("Marker L", list, new Vector2(.5f, 1), Vector2.zero, new Vector2(60, 56), 40, new Color(1f, .25f, .1f));
        markerR = Label("Marker R", list, new Vector2(.5f, 1), Vector2.zero, new Vector2(60, 56), 40, new Color(1f, .25f, .1f));
        markerL.text = ">"; markerR.text = "<";


        fade = Rect("Fade", root, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
        fade.rectTransform.anchorMin = Vector2.zero; fade.rectTransform.anchorMax = Vector2.one;
        fade.color = new Color(0, 0, 0, 0); fade.raycastTarget = false;
    }

    // ---------- menu items ----------
    private void Page(string title, System.Action backTo)
    {
        foreach (var it in items) Destroy(it.text.gameObject);
        items.Clear();
        foreach (var e in extras) Destroy(e);
        extras.Clear();
        header.text = title;
        if (list != null) list.anchoredPosition = new Vector2(0, title == "CONTROLS" ? -222 : 40);
        back = backTo;
        info.text = "";
    }

    private void Add(string label, System.Action action, string infoText = "")
    {
        int index = items.Count;
        var t = Label(label, list, new Vector2(.5f, 1), new Vector2(0, -index * 58), new Vector2(700, 56), 44, Color.white);
        t.text = label; t.characterSpacing = 4;
        t.enableVertexGradient = true;
        t.outlineWidth = .2f; t.outlineColor = new Color32(20, 2, 0, 255);
        t.raycastTarget = true;
        var trigger = t.gameObject.AddComponent<EventTrigger>();
        var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ => { if (selected != index) Select(index, true); });
        var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
        click.callback.AddListener(_ => Activate(index));
        trigger.triggers.Add(enter); trigger.triggers.Add(click);
        items.Add(new Item { text = t, action = action, info = infoText });
    }

    private void Select(int i, bool sound)
    {
        selected = Mathf.Clamp(i, 0, items.Count - 1);
        for (int k = 0; k < items.Count; k++)
        {
            var t = items[k].text;
            bool on = k == selected;
            t.colorGradient = on
                ? new VertexGradient(new Color(1f, .97f, .6f), new Color(1f, .97f, .6f), new Color(1f, .55f, .08f), new Color(1f, .5f, .05f))
                : new VertexGradient(new Color(.95f, .3f, .18f), new Color(.95f, .3f, .18f), new Color(.55f, .04f, .02f), new Color(.5f, .03f, .02f));
            t.rectTransform.localScale = Vector3.one * (on ? 1.08f : 1f);
        }
        var sel = items[selected].text;
        float w = Mathf.Min(sel.preferredWidth * 1.08f, 680);
        markerL.rectTransform.anchoredPosition = sel.rectTransform.anchoredPosition + new Vector2(-w / 2 - 34, 0);
        markerR.rectTransform.anchoredPosition = sel.rectTransform.anchoredPosition + new Vector2(w / 2 + 34, 0);
        info.text = items[selected].info;
        if (sound) Sfx.Ui(Sound.MenuMove, .8f);
    }

    private void Activate(int i)
    {
        if (leaving || i < 0 || i >= items.Count) return;
        Select(i, false);
        Sfx.Ui(Sound.MenuPick, .8f);
        items[i].action?.Invoke();
    }

    // ---------- pages ----------
    private void ShowMain()
    {
        Page("", null);
        Add("NEW GAME", () => { pendingLevel = 1; ShowSkill(ShowMain); }, "Start from Level 1: Quarantine Gate.");
        Add("LOAD GAME", ShowLoad, "Jump straight to any of the four levels.");
        Add("CONTROLS", ShowControls, "How to play.");
        Add("QUIT GAME", Quit, "");
        Select(0, false);
    }

    private void ShowDead()
    {
        int lvl = LastLevelNumber();
        Page($"LEVEL {lvl}:  {LevelData.Names[lvl - 1].ToUpperInvariant()}", null);
        Add("RETRY LEVEL", () => { if (RunState.carried == null) RunState.NewGame(lvl); leaving = true; StartCoroutine(FadeAndLoad(RunState.lastLevel)); },
            "Restart this level with the gear you entered it with.");
        Add("MAIN MENU", () => { leaving = true; StartCoroutine(FadeAndLoad("MainMenu")); }, "Back to the title screen.");
        Add("QUIT GAME", Quit, "");
        Select(0, false);
    }

    private void ShowWin()
    {
        Page("ALL FOUR FACILITIES CLEARED", null);
        float t = RunState.totalTime;
        var stats = Label("Stats", root, new Vector2(.5f, .5f), new Vector2(0, -150), new Vector2(1000, 120), 24, Bone);
        stats.textWrappingMode = TextWrappingModes.Normal; stats.lineSpacing = 12;
        stats.text = $"DIFFICULTY   <color=#FFC860>{RunState.SkillName}  ({RunState.DifficultyPercent}%)</color>\n" +
                     $"KILLS   <color=#FFC860>{RunState.totalKills}</color>          SECRETS   <color=#FFC860>{RunState.totalSecrets}</color>          TIME   <color=#FFC860>{(int)t / 60:00}:{(int)t % 60:00}</color>";
        Add("MAIN MENU", () => { leaving = true; StartCoroutine(FadeAndLoad("MainMenu")); }, "Thanks for playing!");
        Add("QUIT GAME", Quit, "");
        Select(0, false);
    }

    private void ShowLoad()
    {
        Page("LOAD  GAME", ShowMain);
        for (int i = 0; i < LevelData.Names.Length; i++)
        {
            int lvl = i + 1;
            Add($"LEVEL {lvl}", () => { pendingLevel = lvl; ShowSkill(ShowLoad); }, $"Level {lvl}: {LevelData.Names[i]}" + (lvl > 1 ? "  -  starts with the weapons you would have by then." : ""));
        }
        Add("BACK", ShowMain);
        Select(0, false);
    }

    private void ShowSkill(System.Action backTo)
    {
        Page("CHOOSE  DIFFICULTY", backTo);
        string[] names = { "EASY", "NORMAL", "HARD", "BRUTAL" };
        var keep = RunState.skill;
        for (int k = 0; k < 4; k++)
        {
            int s = k;
            RunState.skill = (Skill)k;
            Add($"{names[k]}   {RunState.DifficultyPercent}%", () => Begin((Skill)s), RunState.SkillInfo);
        }
        RunState.skill = keep;
        Add("BACK", backTo);
        Select((int)keep, false);
    }

    private void ShowControls()
    {
        Page("CONTROLS", ShowMain);
        string[,] left = { { "WASD", "Move" }, { "SHIFT", "Run" }, { "SPACE", "Jump" }, { "MOUSE", "Aim" }, { "LEFT CLICK", "Fire" }, { "R", "Reload" } };
        string[,] right = { { "1-5 / WHEEL", "Switch weapon" }, { "G", "Drop gun" }, { "E", "Use / swap gun" }, { "F", "Flashlight" }, { "TAB", "Automap" }, { "ESC", "Pause" } };
        void Column(string[,] rows, float cx)
        {
            for (int i = 0; i < rows.GetLength(0); i++)
            {
                float y = 48 - i * 34;
                var key = Label("Key", root, new Vector2(.5f, .5f), new Vector2(cx - 112, y), new Vector2(200, 30), 19, new Color(1f, .78f, .3f));
                key.text = rows[i, 0]; key.alignment = TextAlignmentOptions.Right;
                var act = Label("Action", root, new Vector2(.5f, .5f), new Vector2(cx + 112, y), new Vector2(200, 30), 19, Bone);
                act.text = rows[i, 1]; act.alignment = TextAlignmentOptions.Left; act.fontStyle = FontStyles.Normal;
                extras.Add(key.gameObject); extras.Add(act.gameObject);
            }
            var line = Rect("Column Line", root, new Vector2(.5f, .5f), new Vector2(cx, 48 - 2.5f * 34), new Vector2(2, 6 * 34));
            var img = line.gameObject.AddComponent<Image>(); img.color = new Color(1f, .6f, .3f, .3f); img.raycastTarget = false;
            extras.Add(line.gameObject);
        }
        Column(left, -270);
        Column(right, 270);
        var menuKeys = Label("Menu Keys", root, new Vector2(.5f, .5f), new Vector2(0, -164), new Vector2(1000, 26), 16, new Color(.75f, .68f, .58f));
        menuKeys.text = "MENU:   W/S or ARROWS  select      ENTER  confirm      ESC  back";
        extras.Add(menuKeys.gameObject);
        Add("BACK", ShowMain, "Find the keycards, open the doors, and hit the EXIT switch.");
        Select(0, false);
    }

    private void Begin(Skill skill)
    {
        RunState.skill = skill;
        RunState.NewGame(pendingLevel);
        leaving = true;
        StartCoroutine(FadeAndLoad("Level" + pendingLevel));
    }

    private System.Collections.IEnumerator FadeAndLoad(string scene)
    {
        for (float t = 0; t < .45f; t += Time.unscaledDeltaTime)
        {
            fade.color = new Color(0, 0, 0, t / .45f);
            yield return null;
        }
        SceneManager.LoadScene(scene);
    }

    private void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void LateUpdate()
    {
        // the controls page moves the list down; every other page uses the normal position
        if (list != null && header != null) list.anchoredPosition = new Vector2(0, header.text == "CONTROLS" ? -222 : 40);
    }
}
