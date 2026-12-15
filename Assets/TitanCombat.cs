
using UnityEngine;

public class TitanCombat : MonoBehaviour
{
    [Header("References")]
    public Transform playerCamera;

    [Header("Attack Settings")]
    public float attackRange = 3f;
    public float napeHitRadius = 0.8f;
    public int napeDamage = 1;

    [Header("Back Attack")]
    [Range(0f, 180f)]
    public float backAngle = 70f;

    public void Attack()
    {
        if (playerCamera == null)
        {
            Debug.LogWarning("Player Camera atanmamış!");
            return;
        }

        TitanHealth[] titans =
            FindObjectsByType<TitanHealth>();

        TitanHealth bestTarget = null;
        float bestDistance = float.MaxValue;

        Vector3 origin = playerCamera.position;
        Vector3 direction = playerCamera.forward.normalized;

        foreach (TitanHealth titan in titans)
        {
            if (titan == null || titan.napePoint == null)
                continue;

            // Oyuncu ile ense arasındaki mesafe
            float distance = Vector3.Distance(
                origin,
                titan.napePoint.position
            );

            if (distance > attackRange)
                continue;

            // Oyuncu titanın arka tarafında mı?
            Vector3 toPlayer =
                transform.position - titan.transform.position;

            toPlayer.y = 0f;

            Vector3 titanForward = titan.transform.forward;
            titanForward.y = 0f;

            if (toPlayer.sqrMagnitude < 0.001f ||
                titanForward.sqrMagnitude < 0.001f)
                continue;

            float angle = Vector3.Angle(
                titanForward,
                toPlayer
            );

            // Ön taraftan ense saldırısını engelle
            if (angle < 180f - backAngle)
                continue;

            // Kamera nişanı enseye yakın geçmeli
            Vector3 toNape =
                titan.napePoint.position - origin;

            float alongRay = Vector3.Dot(
                toNape,
                direction
            );

            if (alongRay < 0f || alongRay > attackRange)
                continue;

            Vector3 closestPoint =
                origin + direction * alongRay;

            float missDistance = Vector3.Distance(
                closestPoint,
                titan.napePoint.position
            );

            if (missDistance > napeHitRadius)
                continue;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestTarget = titan;
            }
        }

        if (bestTarget == null)
        {
            Debug.Log(
                "Ense vuruşu başarısız: Mesafe, açı veya nişan uygun değil."
            );
            return;
        }

        bestTarget.TakeDamage(napeDamage);

        Debug.Log(
            "Ense vuruşu başarılı: " + bestTarget.name
        );
    }
}
