using UnityEngine;

// Grenade thrown by attack drones. Explodes on contact with anything.
public class Bomb : MonoBehaviour
{
    public float damage = 55;
    private bool spent;

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.collider.GetComponentInParent<UFO>() == null && collision.collider.GetComponentInParent<Bomb>() == null) Burst();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.GetComponentInParent<PlayerController>() != null) Burst();
    }

    private void Update()
    {
        if (transform.position.y < .35f) Burst();
    }

    private void Burst()
    {
        if (spent) return;
        spent = true;
        Fx.Explosion(transform.position + Vector3.up * .3f, 3.6f, damage * RunState.EnemyDamage, false);
        Destroy(gameObject);
    }
}
