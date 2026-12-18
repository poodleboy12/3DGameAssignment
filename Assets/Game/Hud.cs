using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Classic status bar, messages, automap (Tab), pause menu (Esc) and the
// end-of-level tally screen. Built entirely from code.
public class Hud : MonoBehaviour
{
    public static Hud Instance { get; private set; }
    public bool Paused { get; private set; }

    private static readonly Color Panel = new Color(.09f, .09f, .1f, .94f);
    private static readonly Color Edge = new Color(.32f, .3f, .27f, 1f);
    private static readonly Color Digits = new Color(.95f, .2f, .12f);

    private Transform canvas;
    private TextMeshProUGUI ammoBig, healthBig, armorBig, arms, status, keysLabel, ammoTable, message, prompt, title, center, tally;
    private Image hurt, bonus, cross, mapPlayer;
    private Image[] keyIcons = new Image[3];
    private RawImage automap;
    private Texture2D mapTexture;
    private GameObject pausePanel, tallyPanel, mapPanel;
    private float messageUntil, titleUntil, tallyStart, titleStart;
    private CanvasGroup titleCard, deathCard;
    private float deadStart = -1;
    private TextMeshProUGUI tallyTag, tallyName;
    private readonly TextMeshProUGUI[] tallyValues = new TextMeshProUGUI[4];

    // Big styled heading: drop shadow + gradient letters with a dark outline, thickened.
    private static TextMeshProUGUI Heading(Transform parent, Vector2 pos, Vector2 size, float fontSize, string text, VertexGradient gradient)
    {
        var shadow = Text("Heading Shadow", parent, new Vector2(.5f, .5f), new Vector2(.5f, .5f), pos + new Vector2(4, -4), size, fontSize, TextAlignmentOptions.Center, new Color(0, 0, 0, .75f));
        shadow.text = text; shadow.characterSpacing = 5;
        shadow.fontMaterial.SetFloat(ShaderUtilities.ID_FaceDilate, .25f);
        var t = Text("Heading", parent, new Vector2(.5f, .5f), new Vector2(.5f, .5f), pos, size, fontSize, TextAlignmentOptions.Center, Color.white);
        t.text = text; t.characterSpacing = 5;
        t.enableVertexGradient = true; t.colorGradient = gradient;
        t.outlineWidth = .18f; t.outlineColor = new Color32(30, 4, 2, 255);
        t.fontMaterial.SetFloat(ShaderUtilities.ID_FaceDilate, .25f);
        return t;
    }

    private static void HazardEdges(Transform band, Color tint)
    {
        foreach (float edge in new[] { 0f, 1f })
        {
            var s = Rect("Hazard", band, new Vector2(0, edge), new Vector2(1, edge), new Vector2(0, edge == 0 ? 4 : -4), new Vector2(0, 8)).gameObject.AddComponent<RawImage>();
            s.texture = Fx.Tex("Hazard"); s.uvRect = new Rect(0, 0, 160, .5f); s.color = tint; s.raycastTarget = false;
        }
    }
    private LevelBuilder level;
    private PlayerController player;

    private void Awake()
    {
        Instance = this;
        level = GetComponent<LevelBuilder>();
        if (EventSystem.current == null && FindAnyObjectByType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        Build();
    }

    private void OnDestroy() { if (Instance == this) Instance = null; Time.timeScale = 1; }

    // ---------------- ui helpers ----------------
    private static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Vector2? pivot = null)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var r = (RectTransform)go.transform;
        r.SetParent(parent, false);
        r.anchorMin = anchorMin; r.anchorMax = anchorMax; r.pivot = pivot ?? (anchorMin + anchorMax) / 2;
        r.anchoredPosition = pos; r.sizeDelta = size;
        return r;
    }

    private static Image Img(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Color c)
    {
        var img = Rect(name, parent, aMin, aMax, pos, size).gameObject.AddComponent<Image>();
        img.color = c; img.raycastTarget = false;
        return img;
    }

    private static TextMeshProUGUI Text(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, float fontSize, TextAlignmentOptions align, Color c)
    {
        var t = Rect(name, parent, aMin, aMax, pos, size).gameObject.AddComponent<TextMeshProUGUI>();
        t.fontSize = fontSize; t.alignment = align; t.color = c; t.raycastTarget = false;
        t.fontStyle = FontStyles.Bold; t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }

    private static void Fit(TextMeshProUGUI t, float max)
    {
        t.enableAutoSizing = true; t.fontSizeMax = max; t.fontSizeMin = 8;
        t.overflowMode = TextOverflowModes.Truncate;
    }

    private Button MenuButton(Transform parent, string label, float y, UnityEngine.Events.UnityAction action)
    {
        var bg = Rect(label, parent, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, y), new Vector2(330, 52)).gameObject.AddComponent<Image>();
        bg.color = new Color(.25f, .07f, .05f, .95f);
        var b = bg.gameObject.AddComponent<Button>();
        var colors = b.colors; colors.highlightedColor = new Color(1f, .55f, .4f); colors.pressedColor = new Color(.7f, .3f, .2f); b.colors = colors;
        b.onClick.AddListener(action);
        Text("label", bg.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 26, TextAlignmentOptions.Center, new Color(1f, .85f, .7f)).text = label;
        return b;
    }

    // ---------------- build ----------------
    private void Build()
    {
        var go = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvas = go.transform;
        var cv = go.GetComponent<Canvas>(); cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.sortingOrder = 10;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720); scaler.matchWidthOrHeight = .5f;

        hurt = Img("Damage", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Color.clear);
        bonus = Img("Bonus", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Color.clear);

        // crosshair
        var c = Rect("Crosshair", canvas, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(4, 4));
        cross = c.gameObject.AddComponent<Image>(); cross.raycastTarget = false;
        foreach (var off in new[] { new Vector2(0, 9), new Vector2(0, -9), new Vector2(9, 0), new Vector2(-9, 0) })
            Img("tick", c, new Vector2(.5f, .5f), new Vector2(.5f, .5f), off, off.x == 0 ? new Vector2(2, 7) : new Vector2(7, 2), new Color(1, 1, 1, .8f));

        // status bar
        var bar = Img("Status Bar", canvas, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 92), Panel).transform;
        ((RectTransform)bar).pivot = new Vector2(.5f, 0);
        ((RectTransform)bar).anchoredPosition = Vector2.zero;
        // worn metal plate, hazard-striped top edge, a recessed bevelled well per section, rivets between
        var metal = Rect("Metal", bar, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject.AddComponent<RawImage>();
        metal.texture = Fx.Tex("BarMetal"); metal.uvRect = new Rect(0, 0, 14, 1.4f); metal.raycastTarget = false;
        var stripe = Rect("Hazard Edge", bar, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 3), new Vector2(0, 6)).gameObject.AddComponent<RawImage>();
        stripe.texture = Fx.Tex("Hazard"); stripe.uvRect = new Rect(0, 0, 160, .5f); stripe.raycastTarget = false;
        Img("Top Edge", bar, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -1), new Vector2(0, 2), new Color(0, 0, 0, .9f));
        float[] splits = { 0, .14f, .3f, .43f, .6f, .75f, .83f, 1 };
        for (int i = 0; i + 1 < splits.Length; i++)
        {
            var well = Img("Well", bar, new Vector2(splits[i], 0), new Vector2(splits[i + 1], 1), Vector2.zero, Vector2.zero, new Color(.05f, .045f, .04f, .9f)).rectTransform;
            well.offsetMin = new Vector2(i == 0 ? 8 : 5, 7); well.offsetMax = new Vector2(i == splits.Length - 2 ? -8 : -5, -9);
            Color shade = new Color(0, 0, 0, .85f), light = new Color(.62f, .58f, .52f, .7f);
            Img("Bevel T", well, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -1), new Vector2(0, 2), shade);
            Img("Bevel L", well, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 0), new Vector2(2, 0), shade);
            Img("Bevel B", well, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(0, 2), light);
            Img("Bevel R", well, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-1, 0), new Vector2(2, 0), light);
            if (i > 0)
                foreach (float y in new[] { 12f, 72f })
                {
                    Img("Rivet", bar, new Vector2(splits[i], 0), new Vector2(splits[i], 0), new Vector2(0, y), new Vector2(6, 6), new Color(.2f, .19f, .17f));
                    Img("Rivet Shine", bar, new Vector2(splits[i], 0), new Vector2(splits[i], 0), new Vector2(-1, y + 1), new Vector2(3, 3), new Color(.75f, .7f, .62f));
                }
        }
        TextMeshProUGUI Section(string label, float a, float b, out TextMeshProUGUI big, float size = 42)
        {
            var lab = Text(label, bar, new Vector2(a, 0), new Vector2(b, 0), Vector2.zero, Vector2.zero, 13, TextAlignmentOptions.Center, new Color(.75f, .72f, .66f));
            lab.text = label;
            lab.rectTransform.pivot = new Vector2(.5f, 0); lab.rectTransform.offsetMin = new Vector2(4, 8); lab.rectTransform.offsetMax = new Vector2(-4, 25);
            big = Text(label + " value", bar, new Vector2(a, 0), new Vector2(b, 1), Vector2.zero, Vector2.zero, size, TextAlignmentOptions.Center, Digits);
            big.rectTransform.offsetMin = new Vector2(10, 22); big.rectTransform.offsetMax = new Vector2(-10, -11);
            Fit(big, size);
            big.enableVertexGradient = true;                                   // lit from above, like stamped digits
            big.colorGradient = new VertexGradient(Color.white, Color.white, new Color(.62f, .6f, .58f), new Color(.62f, .6f, .58f));
            big.outlineWidth = .18f; big.outlineColor = new Color32(15, 8, 4, 255);
            lab.color = new Color(.85f, .78f, .64f); lab.characterSpacing = 3;
            return big;
        }
        Section("AMMO", 0, .14f, out ammoBig);
        Section("HEALTH", .14f, .3f, out healthBig);
        Section("ARMS", .3f, .43f, out arms, 22);
        arms.textWrappingMode = TextWrappingModes.Normal;
        Section("", .43f, .6f, out status, 30);
        status.color = new Color(.9f, .85f, .75f);
        Section("ARMOR", .6f, .75f, out armorBig);
        Section("KEYS", .75f, .83f, out keysLabel, 10);
        // key slots: centred inside the KEYS box (same inner area as the other sections' numbers)
        var keyArea = Rect("Key Slots", bar, new Vector2(.75f, 0), new Vector2(.83f, 1), Vector2.zero, Vector2.zero);
        keyArea.offsetMin = new Vector2(4, 24); keyArea.offsetMax = new Vector2(-4, -10);
        for (int i = 0; i < 3; i++)
            keyIcons[i] = Img("Key", keyArea, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2((i - 1) * 26, 0), new Vector2(18, 28), PlayerController.KeyColors[i]);
        ammoTable = Text("Ammo Table", bar, new Vector2(.83f, 0), new Vector2(1, 1), new Vector2(0, 0), new Vector2(-16, -10), 17, TextAlignmentOptions.Left, new Color(.95f, .8f, .45f));
        Fit(ammoTable, 17);
        ammoTable.rectTransform.offsetMin = new Vector2(10, 6); ammoTable.rectTransform.offsetMax = new Vector2(-10, -6);
        ammoTable.textWrappingMode = TextWrappingModes.Normal;

        message = Text("Message", canvas, new Vector2(0, 1), new Vector2(0, 1), new Vector2(330, -22), new Vector2(640, 30), 21, TextAlignmentOptions.Left, new Color(1f, .9f, .6f));
        prompt = Text("Prompt", canvas, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, -70), new Vector2(800, 34), 24, TextAlignmentOptions.Center, Color.white);
        prompt.outlineWidth = .25f; prompt.outlineColor = Color.black;
        // level title card: dark band with hazard-striped edges, "LEVEL N" tag, big gradient name, objective, controls
        var card = Rect("Title Card", canvas, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -150), new Vector2(0, 200));
        titleCard = card.gameObject.AddComponent<CanvasGroup>();
        titleCard.interactable = false; titleCard.blocksRaycasts = false;
        Img("Band", card, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, .62f));
        foreach (float edge in new[] { 0f, 1f })
        {
            var edgeStripe = Rect("Hazard", card, new Vector2(0, edge), new Vector2(1, edge), new Vector2(0, edge == 0 ? 4 : -4), new Vector2(0, 8)).gameObject.AddComponent<RawImage>();
            edgeStripe.texture = Fx.Tex("Hazard"); edgeStripe.uvRect = new Rect(0, 0, 160, .5f); edgeStripe.raycastTarget = false;
        }
        var tag = Text("Level Tag", card, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -21), new Vector2(600, 30), 19, TextAlignmentOptions.Center, new Color(.92f, .82f, .66f));
        tag.text = $"-  L E V E L   {level.level}  -"; tag.characterSpacing = 6;
        var shadow = Text("Title Shadow", card, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(4, -58), new Vector2(1200, 70), 56, TextAlignmentOptions.Center, new Color(0, 0, 0, .7f));
        shadow.text = level.LevelName.ToUpperInvariant(); shadow.characterSpacing = 5;
        title = Text("Title", card, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -54), new Vector2(1200, 70), 56, TextAlignmentOptions.Center, Color.white);
        title.text = level.LevelName.ToUpperInvariant(); title.characterSpacing = 5;
        title.enableVertexGradient = true;
        title.colorGradient = new VertexGradient(new Color(1f, .9f, .45f), new Color(1f, .9f, .45f), new Color(.85f, .15f, .04f), new Color(.7f, .08f, .02f));
        title.outlineWidth = .18f; title.outlineColor = new Color32(40, 6, 2, 255);
        title.fontMaterial.SetFloat(ShaderUtilities.ID_FaceDilate, .25f);
        var goal = Text("Objective", card, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -122), new Vector2(1200, 28), 19, TextAlignmentOptions.Center, new Color(1f, .8f, .55f));
        goal.text = $"{RunState.SkillName} ({RunState.DifficultyPercent}%)   -   Find the keycards, reach the EXIT switch";
        var keys = Text("Controls", card, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -158), new Vector2(1240, 24), 14, TextAlignmentOptions.Center, new Color(.75f, .7f, .62f));
        keys.text = "WASD move   SHIFT run   SPACE jump   CLICK fire   R reload   1-5 weapons   G drop gun   E use   F flashlight   TAB map   ESC pause";
        titleStart = Time.time;
        titleUntil = Time.time + 6;
        // death card: blood-red band, hazard edges, big YOU DIED that zooms in
        var dc = Rect("Death Card", canvas, new Vector2(0, .5f), new Vector2(1, .5f), new Vector2(0, 50), new Vector2(0, 210));
        deathCard = dc.gameObject.AddComponent<CanvasGroup>(); deathCard.alpha = 0; deathCard.blocksRaycasts = false;
        Img("Band", dc, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(.16f, 0, 0, .78f));
        HazardEdges(dc, new Color(1f, .35f, .3f));
        center = Heading(dc, new Vector2(0, 22), new Vector2(1200, 120), 100, "YOU DIED",
            new VertexGradient(new Color(1f, .4f, .3f), new Color(1f, .4f, .3f), new Color(.5f, 0, 0), new Color(.4f, 0, 0)));
        var spreads = Text("Death Sub", dc, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, -62), new Vector2(900, 34), 22, TextAlignmentOptions.Center, new Color(.95f, .8f, .7f));
        spreads.text = "THE  INFESTATION  SPREADS"; spreads.characterSpacing = 12;

        // automap
        mapPanel = Img("Automap", canvas, Vector2.zero, Vector2.one, new Vector2(0, 46), new Vector2(0, -92), new Color(0, 0, 0, .82f)).gameObject;
        mapTexture = new Texture2D(level.Width, level.Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        mapTexture.SetPixels32(new Color32[level.Width * level.Height]);   // start fully transparent, not the default grey
        mapTexture.Apply();
        level.SeenDirty = true;
        float cellPx = Mathf.Min(1100f / level.Width, 560f / level.Height);
        automap = Rect("Map", mapPanel.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(level.Width * cellPx, level.Height * cellPx)).gameObject.AddComponent<RawImage>();
        automap.texture = mapTexture; automap.raycastTarget = false;
        mapPlayer = Img("You", automap.transform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(cellPx * .7f, cellPx * .7f), Color.white);
        Img("Nose", mapPlayer.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, cellPx * .25f), new Vector2(cellPx * .2f, cellPx * .5f), Color.white);
        Text("Map Title", mapPanel.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -24), new Vector2(900, 36), 26, TextAlignmentOptions.Center, new Color(1f, .4f, .25f)).text = level.LevelName.ToUpperInvariant() + "  -  AUTOMAP";
        mapPanel.SetActive(false);

        // pause menu
        pausePanel = Img("Pause", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, .7f)).gameObject;
        pausePanel.GetComponent<Image>().raycastTarget = true;
        Text("Paused", pausePanel.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 170), new Vector2(600, 80), 60, TextAlignmentOptions.Center, new Color(1f, .3f, .15f)).text = "PAUSED";
        MenuButton(pausePanel.transform, "RESUME", 70, () => SetPaused(false));
        MenuButton(pausePanel.transform, "RESTART LEVEL", 5, () => { Time.timeScale = 1; SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); });
        MenuButton(pausePanel.transform, "MAIN MENU", -60, () => { Time.timeScale = 1; SceneManager.LoadScene("MainMenu"); });
        MenuButton(pausePanel.transform, "QUIT GAME", -125, Quit);
        Text("Hint", pausePanel.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, -200), new Vector2(900, 30), 18, TextAlignmentOptions.Center, new Color(.8f, .75f, .7f)).text = "Difficulty: " + RunState.SkillName + "   -   Esc to resume";
        pausePanel.SetActive(false);

        // tally
        tallyPanel = Img("Tally", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(.03f, .01f, .01f, .9f)).gameObject;
        var tb = Rect("Tally Band", tallyPanel.transform, new Vector2(0, .5f), new Vector2(1, .5f), new Vector2(0, 165), new Vector2(0, 170));
        Img("Band", tb, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, .55f));
        HazardEdges(tb, Color.white);
        tallyTag = Text("Tally Tag", tb, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 48), new Vector2(800, 30), 20, TextAlignmentOptions.Center, new Color(.92f, .82f, .66f));
        tallyTag.characterSpacing = 8;
        tallyName = Heading(tb, new Vector2(0, -14), new Vector2(1200, 90), 72, "",
            new VertexGradient(new Color(1f, 1f, .75f), new Color(1f, 1f, .75f), new Color(1f, .6f, .1f), new Color(.9f, .5f, .05f)));
        string[] rows = { "KILLS", "ITEMS", "SECRETS", "TIME" };
        for (int i = 0; i < rows.Length; i++)
        {
            float y = 10 - i * 46;
            var lab = Text("Stat " + rows[i], tallyPanel.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(-170, y), new Vector2(300, 42), 30, TextAlignmentOptions.Right, new Color(.92f, .82f, .66f));
            lab.text = rows[i]; lab.characterSpacing = 6;
            tallyValues[i] = Text("Value " + rows[i], tallyPanel.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(170, y), new Vector2(300, 42), 34, TextAlignmentOptions.Left, new Color(1f, .78f, .3f));
            tallyValues[i].outlineWidth = .15f; tallyValues[i].outlineColor = new Color32(20, 6, 0, 255);
        }
        Img("Divider", tallyPanel.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, -60), new Vector2(2, 190), new Color(1f, .7f, .3f, .35f));
        tally = Text("Tally Prompt", tallyPanel.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, -230), new Vector2(1000, 34), 22, TextAlignmentOptions.Center, Color.white);
        tallyPanel.SetActive(false);
    }

    private static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    public void Message(string text, float seconds = 2.8f)
    {
        message.text = text;
        messageUntil = Time.time + seconds;
    }

    private void SetPaused(bool paused)
    {
        if (level.Completed || (player != null && player.Dead)) paused = false;
        Paused = paused;
        pausePanel.SetActive(paused);
        Time.timeScale = paused ? 0 : 1;
        Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = paused;
        AudioListener.pause = paused;
    }

    public void ShowIntermission()
    {
        tallyPanel.SetActive(true);
        tallyStart = Time.unscaledTime;
        mapPanel.SetActive(false);
        Sfx.Ui(Sound.Secret, .8f, .7f);
    }

    private static string Pct(int a, int b) => b == 0 ? "100%" : Mathf.RoundToInt(100f * a / b) + "%";

    // ---------------- per frame ----------------
    private void Update()
    {
        if (player == null) player = PlayerController.Instance;
        if (player == null) return;
        var kb = Keyboard.current;

        if (level.Completed)
        {
            float k = Mathf.Clamp01((Time.unscaledTime - tallyStart) / 1.6f);
            int kills = Mathf.RoundToInt(level.Kills * k), items = Mathf.RoundToInt(level.Items * k), secrets = Mathf.RoundToInt(level.Secrets * k);
            float t = level.Elapsed;
            bool last = level.level >= LevelData.Maps.Length;
            tallyTag.text = last ? "-  FINAL  LEVEL  COMPLETE  -" : $"-  LEVEL  {level.level}  COMPLETE  -";
            if (tallyName.text != level.LevelName.ToUpperInvariant())
            {
                tallyName.text = level.LevelName.ToUpperInvariant();
                foreach (var h in tallyName.transform.parent.GetComponentsInChildren<TextMeshProUGUI>()) if (h.name == "Heading Shadow") h.text = tallyName.text;
            }
            tallyValues[0].text = Pct(kills, level.TotalKills);
            tallyValues[1].text = Pct(items, level.TotalItems);
            tallyValues[2].text = Pct(secrets, level.TotalSecrets);
            tallyValues[3].text = $"{(int)t / 60:00}:{(int)t % 60:00}";
            tally.text = k >= 1 ? (last ? "PRESS  SPACE  OR  CLICK  TO  FINISH  THE  GAME" : "PRESS  SPACE  OR  CLICK  TO  ENTER  " + LevelData.Names[level.level].ToUpperInvariant()) : "";
            tally.alpha = .55f + .45f * Mathf.Sin(Time.unscaledTime * 4);
            bool go = (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)) || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
            if (go && Time.unscaledTime - tallyStart > 1.2f) level.LoadNext();
            return;
        }

        if (kb != null && kb.escapeKey.wasPressedThisFrame) SetPaused(!Paused);
        if (Paused) return;
        if (kb != null && kb.tabKey.wasPressedThisFrame) mapPanel.SetActive(!mapPanel.activeSelf);

        // status bar
        int ammoType = player.WeaponAmmoType;
        ammoBig.text = player.Reloading ? "<size=55%>RELOADING</size>" : $"{player.mag[player.Weapon]}<size=55%><color=#B8A890> / {player.Reserve}</color></size>";
        healthBig.text = player.Health + "%";
        healthBig.color = player.Health > 50 ? Digits : (Mathf.Repeat(Time.time, .6f) < .3f || player.Health > 25 ? new Color(1f, .5f, .1f) : Digits);
        armorBig.text = player.Armor + "%";
        armorBig.color = player.ArmorClass == 2 ? new Color(.35f, .6f, 1f) : player.ArmorClass == 1 ? new Color(.3f, .95f, .4f) : Digits;
        string Arm(int i) => player.owned[i] ? (player.Weapon == i ? $"<color=#FFFFFF>{i + 1}</color>" : $"<color=#FFC04A>{i + 1}</color>") : $"<color=#4A4440>{i + 1}</color>";
        arms.text = $"{Arm(0)} {Arm(1)} {Arm(2)}\n{Arm(3)} {Arm(4)}";
        // weapon name centred; KILLS and SECRETS on their own lines, labels and numbers in two aligned columns
        status.text = $"{player.WeaponName}\n<size=50%><color=#D8CFC0><align=left><indent=12%>KILLS<pos=66%>{level.Kills}/{level.TotalKills}\nSECRETS<pos=66%>{level.Secrets}/{level.TotalSecrets}</indent></align></color></size>";
        keysLabel.text = "";
        for (int i = 0; i < 3; i++) keyIcons[i].color = player.keys[i] ? PlayerController.KeyColors[i] : new Color(.18f, .17f, .16f);
        ammoTable.text = "";
        for (int i = 0; i < 3; i++)
            ammoTable.text += $"{PlayerController.AmmoNames[i]}  <color=#FFFFFF>{player.ammo[i],3}</color> / {PlayerController.MaxAmmo[i]}\n";

        // flashes
        float hurtK = Mathf.Clamp01(1 - (Time.time - player.HurtTime) / .45f);
        hurt.color = new Color(.8f, 0, 0, player.Dead ? .45f : hurtK * .38f);
        bonus.color = new Color(1f, .85f, .2f, Mathf.Clamp01(1 - (Time.time - player.PickupTime) / .25f) * .18f);
        cross.color = Time.time - player.HitTime < .12f ? new Color(1f, .3f, .2f) : new Color(1, 1, 1, .9f);

        message.alpha = Mathf.Clamp01((messageUntil - Time.time) / .5f);
        if (titleCard != null && !player.Dead)
        {
            float tin = Mathf.Clamp01((Time.time - titleStart) / .5f);               // slide down + fade in
            titleCard.alpha = Mathf.Min(tin, Mathf.Clamp01((titleUntil - Time.time) / 1f));
            ((RectTransform)titleCard.transform).anchoredPosition = new Vector2(0, -150 + (1 - Mathf.SmoothStep(0, 1, tin)) * 60);
        }
        if (player.Dead)
        {
            if (deadStart < 0) deadStart = Time.time;
            float dk = Mathf.Clamp01((Time.time - deadStart) / .6f);
            deathCard.alpha = dk;
            if (titleCard != null) titleCard.alpha = 0;                                  // hide the level title behind it
            center.transform.localScale = Vector3.one * Mathf.Lerp(1.35f, 1f, Mathf.SmoothStep(0, 1, dk));
        }
        else { deathCard.alpha = 0; deadStart = -1; }
        string p = player.LookingAt != null ? player.LookingAt.Prompt(player) : null;
        if (p == null && player.SwapOffer != null) p = $"[E]  SWAP {player.WeaponName} FOR {player.SwapOffer.name.ToUpperInvariant()}   (hands full: 3 guns max)";
        if (p == null && !player.Reloading && player.mag[player.Weapon] == 0) p = player.Reserve > 0 ? "[R]  RELOAD" : "OUT OF AMMO  -  SWITCH WEAPON";
        prompt.text = p ?? "";

        if (mapPanel.activeSelf) DrawMap();
    }

    private bool BordersFloor(int x, int y)
    {
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= level.Width || ny >= level.Height || !level.Seen[nx, ny]) continue;
                char c = level.CharAt(nx, ny);
                if (c != '#' && c != '%' && c != 'S' && c != 'X') return true;
            }
        return false;
    }

    private void DrawMap()
    {
        if (level.SeenDirty)
        {
            level.SeenDirty = false;
            var pixels = new Color32[level.Width * level.Height];
            for (int y = 0; y < level.Height; y++)
                for (int x = 0; x < level.Width; x++)
                {
                    Color32 col = new Color32(0, 0, 0, 0);
                    if (level.Seen[x, y])
                    {
                        char ch = level.CharAt(x, y);
                        var door = level.DoorAt(x, y);
                        if (ch == 'X') col = new Color32(40, 230, 80, 255);
                        else if (ch == '#' || ch == '%' || ch == 'S') col = BordersFloor(x, y) ? new Color32(200, 55, 40, 255) : new Color32(0, 0, 0, 0);
                        else if (ch == 'o') col = new Color32(110, 90, 60, 255);
                        else if (door != null) col = door.key >= 0 ? (Color32)PlayerController.KeyColors[door.key] : new Color32(200, 170, 60, 255);
                        else if (ch == '~') col = new Color32(40, 120, 30, 255);
                        else col = new Color32(35, 32, 30, 255);
                    }
                    pixels[(level.Height - 1 - y) * level.Width + x] = col;
                }
            mapTexture.SetPixels32(pixels);
            mapTexture.Apply();
        }
        var size = automap.rectTransform.sizeDelta;
        Vector3 pos = player.transform.position;
        float u = (pos.x / LevelBuilder.Cell + .5f) / level.Width, v = (pos.z / LevelBuilder.Cell + .5f) / level.Height;
        mapPlayer.rectTransform.anchoredPosition = new Vector2(u * size.x, v * size.y);
        mapPlayer.rectTransform.localRotation = Quaternion.Euler(0, 0, -player.transform.eulerAngles.y);
    }
}
