using System.Collections;
using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public class TestEnemy : MonoBehaviour, IDamageable
{
    [SerializeField] private int maxHealth = 999;
    [SerializeField] private Color hitFlashColor = Color.white;
    [SerializeField] private float flashDuration = 0.12f;
    [SerializeField] private float knockbackShake = 0.12f;

    private int currentHealth;
    private SpriteRenderer sr;
    private Color originalColor = Color.red;
    private Vector3 basePosition;
    private Coroutine flashRoutine;

    private void Awake()
    {
        currentHealth = maxHealth;
        sr = GetComponent<SpriteRenderer>();
        if (sr != null) originalColor = sr.color;
        basePosition = transform.position;
    }

    public void TakeDamage(int amount, Vector2 hitDirection)
    {
        currentHealth -= amount;
        Debug.Log($"[TestEnemy] {name} getroffen! Schaden: {amount}, Rest-HP: {currentHealth}");

        if (flashRoutine != null) StopCoroutine(flashRoutine);
        flashRoutine = StartCoroutine(HitFeedbackRoutine(hitDirection));
    }

    private IEnumerator HitFeedbackRoutine(Vector2 hitDirection)
    {
        if (sr != null) sr.color = hitFlashColor;
        transform.position = basePosition + (Vector3)(hitDirection.normalized * knockbackShake);

        yield return new WaitForSeconds(flashDuration);

        if (sr != null) sr.color = originalColor;
        transform.position = basePosition;
        flashRoutine = null;
    }
}