using UnityEngine;

public class SlimeBlobThrower : MonoBehaviour
{
    private SlimeController controller;
    private SlimeData data;
    private SlimeBlob blobPrefab;

    private SlimeBlob activeBlob;
    private LineRenderer aimLine;
    private Sprite fallbackBlobSprite;

    private bool isHoldingBlobButton;
    private bool isAiming;
    private float holdTimer;
    private Vector2 currentAimDirection = Vector2.right;
    private float clingCooldownTimer;

    public bool HasActiveBlob => activeBlob != null;
    public bool IsAiming => isAiming;

    public void Initialize(SlimeController slimeController, SlimeData slimeData, SlimeBlob prefab)
    {
        controller = slimeController;
        data = slimeData;
        blobPrefab = prefab;

        SetupAimLine();
    }

    public void StartClingCooldown(float duration = 0.25f)
    {
        clingCooldownTimer = duration;
    }

    private void OnDisable()
    {
        CancelAiming();
    }

    private void OnDestroy()
    {
        CancelAiming();
        if (activeBlob != null)
            Destroy(activeBlob.gameObject);
    }

    public void Tick(float unscaledDeltaTime)
    {
        if (controller == null || data == null) return;

        if (clingCooldownTimer > 0f)
            clingCooldownTimer -= Time.deltaTime;

        if (activeBlob != null)
        {
            activeBlob.SetBounceAvailableVisual(controller.Abilities.CanUseBlobReset());
            CheckBlobTouchInteraction();
        }

        if (!controller.Abilities.canThrowBlob)
        {
            CancelAiming();
            return;
        }

        HandleInput(unscaledDeltaTime);
    }

    private void HandleInput(float unscaledDeltaTime)
    {
        var input = controller.Input;

        // Wenn bereits ein Blob draußen ist -> Tastendruck ruft ihn zurück
        if (activeBlob != null)
        {
            if (input.HasBufferedBlob)
            {
                input.ConsumeBlobBuffer();
                activeBlob.Recall();
            }
            return;
        }

        // Nach einem Blob-Absprung erst wieder nach Bodenkontakt werfbar
        if (!controller.Abilities.CanUseBlobReset())
        {
            CancelAiming();
            return;
        }

        // Modus 1: Reiner 8-Richtungen-Sofortwurf
        if (data.blobAimMode == BlobAimMode.Instant8Way)
        {
            if (input.HasBufferedBlob)
            {
                input.ConsumeBlobBuffer();
                Vector2 dir = GetSnapped8WayDirection(input.MoveInput);
                ThrowBlob(dir);
            }
            return;
        }

        // Modus 2: Tap = 8-Wege-Sofortwurf, Hold = Ziel-Linie (+ optionale Zeitlupe)
        if (input.HasBufferedBlob && !isHoldingBlobButton)
        {
            input.ConsumeBlobBuffer();
            isHoldingBlobButton = true;
            isAiming = false;
            holdTimer = 0f;
            currentAimDirection = GetSnapped8WayDirection(input.MoveInput);
        }

        if (isHoldingBlobButton)
        {
            holdTimer += unscaledDeltaTime;

            if (!isAiming && holdTimer >= data.blobAimHoldThreshold)
                StartAiming();

            if (isAiming)
            {
                UpdateAimDirection(input.RawAimInput);
                UpdateAimLineVisual();
            }

            if (input.BlobReleasedThisFrame || !input.BlobHeld)
            {
                Vector2 finalDir = isAiming
                    ? currentAimDirection
                    : GetSnapped8WayDirection(input.MoveInput);

                CancelAiming();
                ThrowBlob(finalDir);
            }
        }
    }

    private void StartAiming()
    {
        isAiming = true;
        if (data.blobAimTimeScale > 0.05f && data.blobAimTimeScale < 1f)
            Time.timeScale = data.blobAimTimeScale;

        if (aimLine != null)
            aimLine.enabled = true;
    }

    private void CancelAiming()
    {
        isHoldingBlobButton = false;
        if (isAiming)
        {
            isAiming = false;
            Time.timeScale = 1f;
        }

        if (aimLine != null)
            aimLine.enabled = false;
    }

    private void UpdateAimDirection(Vector2 rawInput)
    {
        if (rawInput.sqrMagnitude > 0.04f)
            currentAimDirection = rawInput.normalized;
    }

    private Vector2 GetSnapped8WayDirection(Vector2 moveInput)
    {
        Vector2 source = moveInput.sqrMagnitude > 0.04f
            ? moveInput
            : controller.Abilities.LastFacingDirection;

        if (source.sqrMagnitude < 0.01f)
            return Vector2.right;

        float angle = Mathf.Atan2(source.y, source.x) * Mathf.Rad2Deg;
        float snappedAngle = Mathf.Round(angle / 45f) * 45f;
        float rad = snappedAngle * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)).normalized;
    }

    private LayerMask GetStickLayerMask()
    {
        return data.blobStickLayer.value != 0 ? data.blobStickLayer : data.groundLayer;
    }

    private Vector2 GetThrowOrigin()
    {
        if (controller.Motor != null && controller.Motor.BoxCollider != null)
            return (Vector2)transform.position + controller.Motor.BoxCollider.offset;

        return transform.position;
    }

    private void ThrowBlob(Vector2 direction)
    {
        Vector2 origin = GetThrowOrigin();

        if (blobPrefab != null)
        {
            activeBlob = Instantiate(blobPrefab, origin, Quaternion.identity);
        }
        else
        {
            activeBlob = CreateFallbackBlob(origin);
        }

        activeBlob.OnReturned += HandleBlobReturned;
        activeBlob.Initialize(transform, origin, direction, data, GetStickLayerMask());
        controller.Visuals.ApplySquashAndStretch(1.18f, 0.84f);
    }

    private void HandleBlobReturned(SlimeBlob blob)
    {
        if (blob != null)
            blob.OnReturned -= HandleBlobReturned;

        if (activeBlob == blob)
            activeBlob = null;
    }

    private void CheckBlobTouchInteraction()
    {
        if (!activeBlob.IsStuck) return;
        if (controller.StateMachine.CurrentState == controller.BlobClingState) return;
        if (controller.Motor.IsGrounded) return;
        if (clingCooldownTimer > 0f) return;
        if (activeBlob.TimeSinceThrown < data.blobPostThrowGraceTime) return;
        if (!controller.Abilities.CanUseBlobReset()) return;

        float dist = Vector2.Distance(GetThrowOrigin(), activeBlob.transform.position);
        if (dist > data.blobInteractRadius) return;

        controller.EnterBlobCling(activeBlob);
    }

    private void SetupAimLine()
    {
        aimLine = GetComponent<LineRenderer>();
        if (aimLine == null)
        {
            GameObject lineObj = new GameObject("BlobAimLine");
            lineObj.transform.SetParent(transform, false);
            aimLine = lineObj.AddComponent<LineRenderer>();
        }

        aimLine.positionCount = 2;
        aimLine.startWidth = 0.08f;
        aimLine.endWidth = 0.04f;
        aimLine.useWorldSpace = true;
        aimLine.sortingOrder = 20;

        if (aimLine.sharedMaterial == null)
        {
            Shader spriteShader = Shader.Find("Sprites/Default");
            if (spriteShader != null)
                aimLine.material = new Material(spriteShader);
        }

        aimLine.startColor = new Color(0.4f, 1f, 0.65f, 0.9f);
        aimLine.endColor = new Color(0.4f, 1f, 0.65f, 0.15f);
        aimLine.enabled = false;
    }

    private void UpdateAimLineVisual()
    {
        if (aimLine == null) return;

        Vector2 origin = GetThrowOrigin();
        float maxRange = data.blobMaxRange;
        RaycastHit2D hit = Physics2D.CircleCast(origin, data.blobRadius, currentAimDirection, maxRange, GetStickLayerMask());
        Vector2 endPos = hit.collider != null
            ? hit.point
            : origin + currentAimDirection * maxRange;

        aimLine.SetPosition(0, origin);
        aimLine.SetPosition(1, endPos);
    }

    private SlimeBlob CreateFallbackBlob(Vector2 position)
    {
        GameObject go = new GameObject("SlimeBlob_Runtime");
        go.transform.position = position;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = GetOrCreateFallbackSprite();
        sr.sortingOrder = 15;
        go.transform.localScale = Vector3.one * (data.blobRadius * 2.2f);

        return go.AddComponent<SlimeBlob>();
    }

    private Sprite GetOrCreateFallbackSprite()
    {
        if (fallbackBlobSprite != null) return fallbackBlobSprite;

        const int size = 32;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float center = (size - 1) * 0.5f;
        float radiusSq = (size * 0.45f) * (size * 0.45f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - center;
                float dy = y - center;
                bool inside = (dx * dx + dy * dy) <= radiusSq;
                tex.SetPixel(x, y, inside ? Color.white : Color.clear);
            }
        }

        tex.Apply();
        fallbackBlobSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        return fallbackBlobSprite;
    }
}