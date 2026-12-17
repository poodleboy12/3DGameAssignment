using UnityEngine;
using UnityEngine.SceneManagement;
public class Bomb : MonoBehaviour
{
       
    void OnCollisionEnter(Collision collision) {
        Debug.Log("Bomb collision");
        Bomb otherBomb = collision.gameObject.GetComponent<Bomb>();
        if (otherBomb == null) {
            Destroy(gameObject);
        }
        Debug.Log(collision.gameObject);
    }

    private void OnTriggerEnter(Collider other) {
        Debug.Log(other.gameObject);
        if (other.gameObject.CompareTag("Player")) {
            Debug.Log("Game over");
            SceneManager.LoadScene("GameOver");
        }
    }
}
