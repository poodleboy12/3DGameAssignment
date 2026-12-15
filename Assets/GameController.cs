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
        int count = FindObjectsByType<Terrorist>(FindObjectsSortMode.None).Length;
        if (count == 0) {
            Debug.Log("Level Complete");
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex + 1);
            // TODO next scene //
        }
    }
}
