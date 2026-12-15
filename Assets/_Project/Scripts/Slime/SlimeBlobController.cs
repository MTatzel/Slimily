using UnityEngine;

public class SlimeBlobController : MonoBehaviour
{
    private SlimeController controller;
    private SlimeData data;

    public SlimeBlobProjectile ActiveBlob { get; private set; }
    public bool HasActiveBlob => ActiveBlob != null;

    public void Initialize(SlimeController slimeController, SlimeData slimeData)
    {
        controller = slimeController;
        data = slimeData;
    }

    public void HandleInput()
    {
        if (controller == null) return;

        // 1. Platz tauschen (Kreis/B, E, mittlere Maustaste)
        if (controller.Input.HasBufferedSwap && HasActiveBlob)
        {
            controller.Input.ConsumeSwapBuffer();
            ExecuteSwap();
            return;
        }

        // 2. Blob schießen (Viereck/X, J, Linksklick)
        if (controller.Input.HasBufferedAttack && controller.Abilities.CanUseBlob(controller.Motor.IsGrounded))
        {
            controller.Input.ConsumeAttackBuffer();
            ShootBlob();
        }
    }

    public void ClearActiveBlob()
    {
        if (ActiveBlob != null)
        {
            ActiveBlob.OnHitEnemy -= HandleBlobHitEnemy;
            Destroy(ActiveBlob.gameObject);
            ActiveBlob = null;
        }
    }

    private void ShootBlob()
    {
        ClearActiveBlob();

        Vector2 origin = GetOrigin();
        Vector2 shootDir = Get8WayShootDirection();
        float speed = (data != null && data.blobSpeed > 1f) ? data.blobSpeed : 18f;
        float spawnOffset = 0.25f;

        LayerMask solidMask = data != null ? (data.groundLayer | data.nonStickyLayer) : Physics2D.AllLayers;
        RaycastHit2D immediateWall = Physics2D.Raycast(origin, shootDir, spawnOffset, solidMask);
        Vector2 spawnPos = immediateWall.collider != null
            ? origin + shootDir * Mathf.Max(0.02f, immediateWall.distance - 0.05f)
            : origin + shootDir * spawnOffset;

        GameObject blobObj = new GameObject("SlimeBlob");
        ActiveBlob = blobObj.AddComponent<SlimeBlobProjectile>();
        ActiveBlob.OnHitEnemy += HandleBlobHitEnemy;
        ActiveBlob.Initialize(spawnPos, shootDir * speed, data, controller.gameObject);

        controller.Abilities.ConsumeBlobShot(controller.Motor.IsGrounded);
        controller.Visuals.ApplySquashAndStretch(1.22f, 0.82f);
    }

    private void ExecuteSwap()
    {
        if (ActiveBlob == null) return;

        SlimeBlobProjectile blob = ActiveBlob;
        ActiveBlob = null;
        blob.OnHitEnemy -= HandleBlobHitEnemy;

        bool attachOnArrival = false;
        Vector2 snappedNormal = Vector2.up;
        Vector2 targetCenter = blob.Position;
        Vector2 inheritedVelocity = blob.IsStuck ? Vector2.zero : blob.Velocity;

        if (blob.IsStuck)
        {
            snappedNormal = controller.Motor.SnapToCardinal(blob.StuckNormal);
            float extent = controller.Motor.GetColliderExtent(-snappedNormal);
            float skin = data != null ? data.skinWidth : 0.015f;
            targetCenter = blob.StuckPoint + snappedNormal * (extent + skin);

            bool isNonSticky = controller.Motor.IsNonStickyCollider(blob.StuckCollider);
            attachOnArrival = !isNonSticky && controller.Abilities.CanAttachToSurface(snappedNormal);
        }

        Destroy(blob.gameObject);

        if (attachOnArrival)
        {
            controller.Motor.TeleportTo(targetCenter, true, snappedNormal);
            controller.Motor.Velocity = Vector2.zero;
            controller.Visuals.ApplySquashAndStretch(1.28f, 0.76f);
            controller.StateMachine.ChangeState(controller.GroundedState);
        }
        else
        {
            controller.Motor.TeleportTo(targetCenter, false);
            controller.Motor.Velocity = inheritedVelocity;
            controller.Abilities.RefreshChargesAfterBlobSwap();
            controller.Visuals.ApplySquashAndStretch(0.78f, 1.25f);
            controller.StateMachine.ChangeState(controller.AirborneState);
        }
    }

    private void HandleBlobHitEnemy(SlimeBlobProjectile blob, Collider2D enemyCollider, Vector2 hitPoint, Vector2 travelDir)
    {
        if (blob != ActiveBlob) return;

        ActiveBlob = null;
        blob.OnHitEnemy -= HandleBlobHitEnemy;

        // 1. Schaden austeilen
        int damage = (data != null && data.blobDamage > 0) ? data.blobDamage : 1;
        IDamageable damageable = enemyCollider != null ? enemyCollider.GetComponentInParent<IDamageable>() : null;
        damageable?.TakeDamage(damage, travelDir);

        // 2. Sichere Zielposition knapp vor dem Gegner berechnen (kein Steckenbleiben in Gegner oder Wand)
        Vector2 enemyCenter = enemyCollider != null ? (Vector2)enemyCollider.bounds.center : hitPoint;
        Vector2 awayDir = hitPoint - enemyCenter;
        awayDir = awayDir.sqrMagnitude > 0.001f ? awayDir.normalized : -travelDir.normalized;

        float slimeExtent = controller.Motor.GetColliderExtent(awayDir);
        Vector2 targetPos = hitPoint + awayDir * (slimeExtent + 0.08f);

        LayerMask solidMask = data != null ? (data.groundLayer | data.nonStickyLayer) : Physics2D.AllLayers;
        RaycastHit2D wallBlock = Physics2D.Linecast(hitPoint, targetPos, solidMask);
        if (wallBlock.collider != null)
            targetPos = wallBlock.point + wallBlock.normal * (slimeExtent + 0.02f);

        // 3. Kleinen Rückprall berechnen
        float backSpeed = (data != null && data.blobEnemyBounceBackSpeed > 0f) ? data.blobEnemyBounceBackSpeed : 6.5f;
        float upVel = (data != null && data.blobEnemyBounceUpVelocity > 0f) ? data.blobEnemyBounceUpVelocity : 9.5f;
        float pogoVel = (data != null && data.blobEnemyPogoUpVelocity > 0f) ? data.blobEnemyPogoUpVelocity : 12.5f;

        Vector2 bounceVel;
        if (travelDir.y < -0.55f)
        {
            // Von oben getroffen -> sauberer Aufwärts-Bounce
            float moveX = controller.Input.MoveInput.x * (data != null ? data.moveSpeed * 0.6f : 4.5f);
            bounceVel = new Vector2(moveX, pogoVel);
        }
        else if (travelDir.y > 0.55f)
        {
            // Von unten getroffen -> sanft nach unten weg
            float moveX = controller.Input.MoveInput.x * (data != null ? data.moveSpeed * 0.5f : 3.5f);
            bounceVel = new Vector2(moveX, -upVel * 0.35f);
        }
        else
        {
            // Seitlich / diagonal getroffen -> kleiner Bogen weg vom Gegner
            float pushSign = Mathf.Abs(travelDir.x) > 0.1f ? -Mathf.Sign(travelDir.x) : Mathf.Sign(awayDir.x);
            if (Mathf.Abs(pushSign) < 0.1f) pushSign = -1f;
            bounceVel = new Vector2(pushSign * backSpeed, upVel);
        }

        // 4. Teleportieren, Schutzzeit geben & Luft-Charges (ohne neuen Luft-Blob) auffrischen
        float invincibility = (data != null && data.blobHitInvincibility > 0f) ? data.blobHitInvincibility : 0.3f;
        controller.GrantAttackInvincibility(invincibility);

        controller.Motor.TeleportTo(targetPos, false);
        controller.Motor.Velocity = bounceVel;
        controller.Abilities.RefreshChargesAfterBlobSwap();

        controller.Visuals.ApplySquashAndStretch(1.32f, 0.72f);
        controller.StateMachine.ChangeState(controller.AirborneState);
    }

    private Vector2 Get8WayShootDirection()
    {
        Vector2 rawAim = controller.Input.RawAimInput;
        Vector2 source = rawAim.sqrMagnitude > 0.04f
            ? rawAim
            : controller.Abilities.LastFacingDirection;

        if (source.sqrMagnitude < 0.01f)
            source = Vector2.right;

        float angle = Mathf.Atan2(source.y, source.x) * Mathf.Rad2Deg;
        float snappedAngle = Mathf.Round(angle / 45f) * 45f;
        float rad = snappedAngle * Mathf.Deg2Rad;
        Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)).normalized;

        if (controller.Motor.IsGrounded && Vector2.Dot(dir, controller.Motor.EffectiveSurfaceNormal) < -0.5f)
        {
            Vector2 n = controller.Motor.SnapToCardinal(controller.Motor.EffectiveSurfaceNormal);
            if (Mathf.Abs(n.y) > 0.5f)
                dir = new Vector2(controller.Abilities.LastFacingDirection.x >= 0f ? 1f : -1f, 0f);
            else
                dir = new Vector2(0f, controller.Abilities.LastFacingDirection.y >= 0f ? 1f : -1f);
        }

        return dir;
    }

    private Vector2 GetOrigin()
    {
        return (Vector2)controller.transform.position
             + (controller.Motor.BoxCollider != null ? controller.Motor.BoxCollider.offset : Vector2.zero);
    }
}