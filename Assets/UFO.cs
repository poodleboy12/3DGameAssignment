using UnityEngine;

public class UFO : MonoBehaviour
{
    public GameObject bomb;
    public float bombInterval = 5f;
    private float timer = 5f; 
    public float force;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        timer -= Time.deltaTime;
        if (timer < 0f) {
            var bombObject = Instantiate(bomb, transform.position, transform.rotation);
            timer = bombInterval;
            var rb = bombObject.GetComponent<Rigidbody>();
            GameObject player = GameObject.Find("PlayerCapsule");
            Vector3 direction = (player.transform.position- this.transform.position);
            direction.y = 0.1f;
            rb.AddForce(direction * force, ForceMode.Impulse);
        }
    }

}
