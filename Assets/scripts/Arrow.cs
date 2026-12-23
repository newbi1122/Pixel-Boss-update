using System.Collections.Generic;
using UnityEngine;

/// Mui ten cua nguoi choi: gay sat thuong cho boss, bien mat khi cham dat.
/// Boss dung Arrow.TryGetThreat de biet khi nao co mui ten bay toi.
[RequireComponent(typeof(Rigidbody2D))]
public class Arrow : MonoBehaviour
{
    public int damage = 10;
    public static readonly List<Arrow> Active = new List<Arrow>();
    Rigidbody2D rb;
    bool hit;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ClearActive() { Active.Clear(); }

    void Awake() { rb = GetComponent<Rigidbody2D>(); }
    void OnEnable() { if (!Active.Contains(this)) Active.Add(this); }
    void OnDisable() { Active.Remove(this); }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (hit) return;
        var boss = other.GetComponentInParent<BossController>();
        if (boss != null)
        {
            if (boss.IsDead) return;
            hit = true;
            boss.TakeDamage(damage, transform);
            Destroy(gameObject);
        }
        else if (!other.isTrigger && other.GetComponentInParent<playercontroller>() == null)
        {
            hit = true;
            Destroy(gameObject);   // trung dat/tuong
        }
    }

    public static bool TryGetThreat(Transform boss, float maxDistance)
    {
        if (boss == null) return false;
        Vector3 bPos = boss.position;
        for (int i = Active.Count - 1; i >= 0; i--)
        {
            var a = Active[i];
            if (a == null || a.rb == null || a.hit) continue;
            Vector3 aPos = a.transform.position;
            float dx = bPos.x - aPos.x;
            if (Mathf.Abs(dx) > maxDistance) continue;
            if (Mathf.Abs(aPos.y - bPos.y) > 3f) continue;
            float vx = a.rb.linearVelocity.x;
            if (Mathf.Abs(vx) < 0.1f) continue;
            if (vx * dx > 0f || Mathf.Abs(dx) < 0.5f) return true;   // dang bay ve phia boss
        }
        return false;
    }
}
