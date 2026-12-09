using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
public class Terrorist : MonoBehaviour
{
    public float speed = 0.1f;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        if (Mouse.current.leftButton.wasPressedThisFrame) {
            Ray ray = Camera.main.ViewportPointToRay(new Vector3(0.5f, 0.5f));
            if (Physics.Raycast(ray, out RaycastHit hit)) {
                Debug.Log("Hit: " + hit.collider.gameObject.name);
                if (hit.collider.gameObject == this.gameObject) {
                    Destroy(this.gameObject);
                }
            }
        }
        
        // Move towards player
        GameObject player = GameObject.Find("PlayerCapsule");
        Vector3 direction = (player.transform.position- this.transform.position).normalized;
        this.transform.position += speed * direction;
    }
    private void OnTriggerEnter(Collider other) {
        Debug.Log(other.gameObject);
        if (other.gameObject.CompareTag("Player")) {
            Debug.Log("Game over");
            SceneManager.LoadScene("GameOver");
        }
    }
}
