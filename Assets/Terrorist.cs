using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
public class Terrorist : MonoBehaviour
{
    public float speed = 0.1f;
    public float followRadius = 100;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
         GameObject player = GameObject.Find("PlayerCapsule");
        if (Vector3.Distance(player.transform.position, this.transform.position) < followRadius) {
            // Move towards player
            Vector3 direction = (player.transform.position- this.transform.position).normalized;
            this.transform.position += speed * direction;
            this.transform.forward = direction;
        }
    
    }
    private void OnTriggerEnter(Collider other) {
        Debug.Log(other.gameObject);
        if (other.gameObject.CompareTag("Player")) {
            Debug.Log("Game over");
            SceneManager.LoadScene("GameOver");
        }
    }
}
