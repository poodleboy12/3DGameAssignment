using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Menu logic for MainMenu, GameOver and YouWin. Adds difficulty and level
// select rows to the main menu at runtime by cloning the existing button.
public class StartButton : MonoBehaviour
{

    private void Start()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Time.timeScale = 1;
        AudioListener.pause = false;
        if (GameObject.Find("Menu Extras") != null) return;    // already built by another StartButton
        var marker = new GameObject("Menu Extras");
        string scene = SceneManager.GetActiveScene().name;
        var template = FindTemplate();
        if (scene == "MainMenu") BuildMainMenu(template);
        else if (scene == "GameOver") BuildGameOver(template);
        else if (scene == "YouWin") BuildWin();
    }

    private static Button FindTemplate()
    {
        foreach (var b in FindObjectsByType<Button>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) return b;
        return null;
    }

    private static TextMeshProUGUI FindText(string contains)
    {
        foreach (var t in FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (t.text.Contains(contains)) return t;
        return null;
    }

    private static Button Clone(Button template, string label, Vector2 pos, Vector2 size, UnityAction action)
    {
        var b = Instantiate(template, template.transform.parent);
        b.name = label;
        for (int i = 0; i < b.onClick.GetPersistentEventCount(); i++) b.onClick.SetPersistentListenerState(i, UnityEventCallState.Off);
        b.onClick.AddListener(action);
        var r = (RectTransform)b.transform;
        r.anchoredPosition = pos; r.sizeDelta = size;
        var t = b.GetComponentInChildren<TextMeshProUGUI>();
        if (t != null) { t.text = label; t.fontSize = Mathf.Min(t.fontSize, size.y * .45f); t.enableAutoSizing = false; }
        return b;
    }

    private TextMeshProUGUI skillInfo;

    private static TextMeshProUGUI Caption(Button template, string text, Vector2 pos)
    {
        var t = new GameObject("Caption", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        t.transform.SetParent(template.transform.parent, false);
        var r = (RectTransform)t.transform;
        r.anchoredPosition = pos; r.sizeDelta = new Vector2(700, 30);
        t.text = text; t.fontSize = 20; t.alignment = TextAlignmentOptions.Center; t.color = new Color(1f, .8f, .75f);
        r.sizeDelta = new Vector2(900, 30);
        return t;
    }

    // All three screens (title, game over, win) are built by MainMenuScreen; the scene's original
    // canvas is hidden. The scene buttons still call StartGame / RetryLevel / ReturnToMenu if shown.
    private static void HideSceneUI()
    {
        foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (c.isRootCanvas) c.gameObject.SetActive(false);
    }

    private void BuildMainMenu(Button template) { HideSceneUI(); MainMenuScreen.Create(); }
    private static void BuildGameOver(Button template) { HideSceneUI(); MainMenuScreen.Create(MainMenuScreen.Mode.Dead); }
    private static void BuildWin() { HideSceneUI(); MainMenuScreen.Create(MainMenuScreen.Mode.Win); }

    public void StartGame()
    {
        RunState.NewGame(1);
        SceneManager.LoadScene("Level1");
    }

    private static void StartAt(int level)
    {
        RunState.NewGame(level);
        SceneManager.LoadScene("Level" + level);
    }

    public void RetryLevel()
    {
        if (RunState.carried == null) RunState.NewGame();
        SceneManager.LoadScene(RunState.lastLevel);
    }

    public void ReturnToMenu()
    {
        SceneManager.LoadScene("MainMenu");
    }
}
