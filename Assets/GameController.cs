using UnityEngine;
using UnityEngine.SceneManagement;
public class GameController : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        Cursor.lockState = CursorLockMode.Locked; 
        Cursor.visible = false;
        int terroistCount = FindObjectsByType<Terrorist>(FindObjectsSortMode.None).Length;
        int alienCount = FindObjectsByType<UFO>(FindObjectsSortMode.None).Length;
        if (terroistCount + alienCount == 0) {
            Debug.Log("Level Complete");
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex + 1);
            // TODO next scene //
        }
    }
}
