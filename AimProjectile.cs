using UnityEngine;

public class AimProjectile : MonoBehaviour
{
    [System.NonSerialized] public AimTrainer owner;
    bool collided;

    void OnCollisionEnter(Collision collision)
    {
        if (collided) return;
        collided = true;
        if (owner != null) owner.Hit(collision.gameObject);
        Destroy(gameObject);
    }
}
