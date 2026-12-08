using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public sealed class HandArGame : MonoBehaviour
{
    [SerializeField] private Camera arCamera;
    [SerializeField] private ArHandTracking handTracking;
    [SerializeField] private ARRaycastManager raycasts;
    [SerializeField] private GameObject ballPrefab;
    [SerializeField] private GameObject charizardPrefab;
    [SerializeField] private GameObject masterBallPrefab;
    [SerializeField] private GameObject shinyCharizardPrefab;
    [SerializeField] private FixedJoystick joystick;
    [SerializeField] private Button throwButton;
    [SerializeField] private Button recallButton;
    [SerializeField] private Button flyButton;
    [SerializeField] private Button landButton;
    [SerializeField] private GameObject ballSelector;
    [SerializeField] private Button previousBallButton;
    [SerializeField] private Button nextBallButton;
    [SerializeField] private Image ballIcon;
    [SerializeField] private Text ballName;
    [SerializeField] private Sprite pokeBallIcon;
    [SerializeField] private Sprite masterBallIcon;
    [SerializeField] private Text instruction;
    [SerializeField] private Material recallBeamMaterial;
    [SerializeField] private HandArPresentation presentation;

    private enum Phase { WaitingForHand, Holding, Flying, Opening, Entering, Controlling, Recalling }

    private const string HoldingPrompt = "Flick forward to throw";
    private const float RecallGripDuration = 0.24f;
    private const float BeamTravelDuration = 0.18f;
    private const float AbsorptionDelay = 0.26f;
    private const float AbsorptionDuration = 0.55f;
    private const float HoverHeight = 0.55f;

    private readonly List<ARRaycastHit> surfaceHits = new();
    private readonly HandFlick flickGesture = new();
    private Phase phase;
    private bool masterBallSelected;
    private GameObject ball;
    private PokeBallShell ballShell;
    private GameObject charizard;
    private Animation movementAnimation;
    private string idleClip;
    private string walkClip;
    private string hoverClip;
    private string landingClip;
    private Vector3 flightStart;
    private Vector3 flightEnd;
    private Vector3 landingUp;
    private float flightTime;
    private float revealTime;
    private Vector3 charizardScale;
    private Vector3 movementVelocity;
    private Vector2 aimPalm;
    private bool flying;
    private float heightAboveSurface;
    private bool landing;
    private float heldTime;
    private float lastPalmTime;
    private float gestureCooldown;
    private Vector2 flick;
    private bool recallGripArmed;
    private float recallGripStart = -1f;
    private float recallTime;
    private LineRenderer recallBeam;
    private Vector3 recallCenterLocal;
    private Vector3 recallStartCenter;
    private Vector3 recallStartScale;
    private Vector3 recallGround;
    private bool recallImpactPlayed;

    private void Start()
    {
        throwButton.onClick.AddListener(ThrowBall);
        recallButton.onClick.AddListener(StartRecall);
        flyButton.onClick.AddListener(TakeOff);
        landButton.onClick.AddListener(Land);
        previousBallButton.onClick.AddListener(CycleBall);
        nextBallButton.onClick.AddListener(CycleBall);
        RefreshBallChoice();
        SetPhase(Phase.WaitingForHand);
    }

    private void OnDestroy()
    {
        throwButton.onClick.RemoveListener(ThrowBall);
        recallButton.onClick.RemoveListener(StartRecall);
        flyButton.onClick.RemoveListener(TakeOff);
        landButton.onClick.RemoveListener(Land);
        previousBallButton.onClick.RemoveListener(CycleBall);
        nextBallButton.onClick.RemoveListener(CycleBall);
    }

    private void Update()
    {
        switch (phase)
        {
            case Phase.WaitingForHand:
            case Phase.Holding:
                UpdateHand();
                break;
            case Phase.Flying:
                UpdateFlight(Time.deltaTime);
                break;
            case Phase.Opening:
                UpdateOpening(Time.deltaTime);
                break;
            case Phase.Entering:
                UpdateEntrance(Time.deltaTime);
                break;
            case Phase.Controlling:
                MoveCharizard(Time.deltaTime);
                UpdateRecallGesture();
                break;
            case Phase.Recalling:
                UpdateRecall(Time.deltaTime);
                break;
        }
    }

    private void UpdateHand()
    {
        float now = Time.unscaledTime;
        if (!handTracking.TryGetPalm(out var palm))
        {
            if (phase == Phase.Holding)
            {
                if (CanFlick(now) && flickGesture.TryFinishOnTrackingLoss(now, out flick))
                {
                    ThrowBall();
                    return;
                }
                if (now - lastPalmTime > 0.52f)
                    DiscardHeldBall();
                else
                    SetInstruction("Bring your hand back into view");
            }

            if (handTracking.Error != null)
                SetInstruction("Hand tracking couldn’t start. Reopen the app.");
#if !UNITY_EDITOR
            else if (ARSession.state == ARSessionState.Unsupported)
                SetInstruction("This device doesn’t support ARCore.");
            else if (ARSession.state < ARSessionState.SessionInitializing)
                SetInstruction("Starting AR camera…");
#endif
            else if (phase == Phase.WaitingForHand)
                SetInstruction("Show your open palm to the rear camera");
            return;
        }

        bool reacquiredHand = now - lastPalmTime > 0.16f;
        lastPalmTime = now;
        Vector3 holdPosition = GetHoldPosition(palm);

        if (phase == Phase.WaitingForHand)
        {
            if (palm.IsGripping)
                return;

            SpawnBall(palm);
            BeginHolding(palm);
        }
        else if (reacquiredHand)
        {
            BeginHolding(palm);
        }

        SetInstruction(HoldingPrompt);
        ball.transform.position = Vector3.Lerp(ball.transform.position, holdPosition,
            1f - Mathf.Exp(-24f * Time.unscaledDeltaTime));

        aimPalm = palm.Viewport;
        if (CanFlick(now) && flickGesture.AddSample(palm, handTracking.PalmSampleTime, out flick))
            ThrowBall();
    }

    private bool CanFlick(float now) => now - heldTime >= 0.20f && now >= gestureCooldown;

    private void SpawnBall(ArHandTracking.Palm palm)
    {
        ball = Instantiate(masterBallSelected ? masterBallPrefab : ballPrefab, GetHoldPosition(palm), arCamera.transform.rotation);
        ballShell = ball.GetComponent<PokeBallShell>();
    }

    private void CycleBall()
    {
        if (phase != Phase.WaitingForHand && phase != Phase.Holding)
            return;

        masterBallSelected = !masterBallSelected;
        RefreshBallChoice();
        if (phase == Phase.Holding && handTracking.TryGetPalm(out var palm))
        {
            Destroy(ball);
            SpawnBall(palm);
            BeginHolding(palm);
        }
        else if (phase == Phase.Holding)
        {
            DiscardHeldBall();
        }
    }

    private void RefreshBallChoice()
    {
        ballIcon.sprite = masterBallSelected ? masterBallIcon : pokeBallIcon;
        ballName.text = masterBallSelected ? "Master Ball · Shiny Charizard" : "Poké Ball · Charizard";
    }

    private Vector3 GetHoldPosition(ArHandTracking.Palm palm)
    {
        return arCamera.ViewportToWorldPoint(new Vector3(palm.Viewport.x, palm.Viewport.y, palm.Depth)) +
            arCamera.transform.up * 0.035f;
    }

    private void BeginHolding(ArHandTracking.Palm palm)
    {
        aimPalm = palm.Viewport;
        heldTime = lastPalmTime = Time.unscaledTime;
        flickGesture.Reset();
        flick = Vector2.zero;
        SetPhase(Phase.Holding);
    }

    private void ThrowBall()
    {
        if (phase != Phase.Holding || ball == null)
            return;

        flightTime = 0f;
        flightStart = ball.transform.position;
        Vector3 flatForward = HorizontalForward();
        Vector3 flatRight = Vector3.Cross(Vector3.up, flatForward);
        float lateral = Mathf.Clamp((aimPalm.x - 0.5f) + flick.x * 1.4f, -0.4f, 0.4f);
        Vector3 cameraPosition = arCamera.transform.position;
        Vector2 aimViewport = new Vector2(0.5f + lateral * 0.5f, 0.35f);
        flightEnd = arCamera.ViewportToWorldPoint(new Vector3(aimViewport.x, aimViewport.y, 1.65f));
        Vector3 horizontal = Vector3.ProjectOnPlane(flightEnd - cameraPosition, Vector3.up);
        if (horizontal.sqrMagnitude < 0.4f || Vector3.Dot(horizontal, flatForward) < 0.5f)
            flightEnd = cameraPosition + (flatForward + flatRight * lateral).normalized * 1.65f - Vector3.up * 0.65f;
        else
            flightEnd.y = Mathf.Min(flightEnd.y, cameraPosition.y - 0.24f);
        landingUp = Vector3.up;

        Vector2 aim = new Vector2(Screen.width * aimViewport.x, Screen.height * aimViewport.y);
        if (raycasts != null && raycasts.Raycast(aim, surfaceHits, TrackableType.PlaneWithinPolygon))
        {
            foreach (var hit in surfaceHits)
            {
                Vector3 normal = hit.pose.rotation * Vector3.up;
                if (Vector3.Dot(normal, Vector3.up) < 0.9f ||
                    Vector3.Distance(cameraPosition, hit.pose.position) > 3f)
                    continue;

                flightEnd = hit.pose.position;
                landingUp = normal;
                break;
            }
        }

        presentation.PlayThrow();
        SetPhase(Phase.Flying);
    }

    private void UpdateFlight(float deltaTime)
    {
        flightTime += deltaTime;
        float t = Mathf.Clamp01(flightTime / 0.64f);
        ball.transform.position = Vector3.Lerp(flightStart, flightEnd + landingUp * 0.045f, t) +
            Vector3.up * (0.42f * 4f * t * (1f - t));
        ball.transform.Rotate(Vector3.right, 600f * deltaTime, Space.Self);
        if (t < 1f)
            return;

        ball.transform.rotation = Quaternion.LookRotation(HorizontalForward(), landingUp);
        revealTime = 0f;
        presentation.PlayBallImpact(flightEnd);
        SetPhase(Phase.Opening);
    }

    private void UpdateOpening(float deltaTime)
    {
        revealTime += deltaTime;
        float open = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(revealTime / 0.24f));
        ballShell.SetOpening(open);
        if (open < 1f)
            return;

        var selectedCharizard = masterBallSelected ? shinyCharizardPrefab : charizardPrefab;
        charizard = Instantiate(selectedCharizard, flightEnd, Quaternion.LookRotation(-HorizontalForward()));
        charizardScale = charizard.transform.localScale;
        charizard.transform.localScale = charizardScale * 0.14f;
        movementVelocity = Vector3.zero;
        heightAboveSurface = 0f;
        flying = landing = false;
        movementAnimation = charizard.GetComponentInChildren<Animation>();
        idleClip = FindClip("defaultwait01");
        walkClip = FindClip("walk01");
        hoverClip = FindClip("20000_defaultwait01_loop");
        landingClip = FindClip("land02", WrapMode.Once);
        string entrance = FindClip("roar01", WrapMode.ClampForever);
        if (entrance != null || idleClip != null)
            movementAnimation.Play(entrance ?? idleClip);
        presentation.PlayRelease(flightEnd + Vector3.up * 0.20f);
        revealTime = 0f;
        SetPhase(Phase.Entering);
    }

    private void UpdateEntrance(float deltaTime)
    {
        revealTime += deltaTime;
        float t = Mathf.Clamp01(revealTime / 0.64f);
        float grow = Mathf.SmoothStep(0.14f, 1f, Mathf.Clamp01(t * 1.55f));
        charizard.transform.localScale = charizardScale * grow;
        presentation.SetContactShadow(charizard.transform.position, grow);
        if (ball != null)
        {
            float close = Mathf.Clamp01(t * 1.6f);
            ballShell.SetOpening(1f - close);
            ball.transform.localScale = Vector3.one * Mathf.Lerp(1f, 0f, close * close);
            if (close >= 1f)
            {
                Destroy(ball);
                ball = null;
            }
        }

        if (t < 1f)
            return;

        recallGripArmed = false;
        recallGripStart = -1f;
        SetPhase(Phase.Controlling);
    }

    private string FindClip(string namePart, WrapMode wrapMode = WrapMode.Loop)
    {
        if (movementAnimation == null)
            return null;

        foreach (AnimationState state in movementAnimation)
        {
            if (!state.name.Contains(namePart))
                continue;

            state.wrapMode = wrapMode;
            return state.name;
        }

        return null;
    }

    private void MoveCharizard(float deltaTime)
    {
        Vector2 input = Vector2.ClampMagnitude(joystick.Direction, 1f);
        Vector3 forward = HorizontalForward();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 steer = input.sqrMagnitude > 0.01f ? right * input.x + forward * input.y : Vector3.zero;
        movementVelocity = Vector3.MoveTowards(movementVelocity, steer * (heightAboveSurface > 0.01f ? 0.81f : 0.55f),
            4.5f * deltaTime);
        bool moving = movementVelocity.sqrMagnitude > 0.0025f;
        if (moving)
        {
            charizard.transform.rotation = Quaternion.RotateTowards(charizard.transform.rotation,
                Quaternion.LookRotation(movementVelocity), 540f * deltaTime);
        }

        Vector3 nextPosition = charizard.transform.position - Vector3.up * heightAboveSurface + movementVelocity * deltaTime;
        Vector3 ground = FollowSurface(nextPosition, deltaTime);
        heightAboveSurface = Mathf.MoveTowards(heightAboveSurface, flying ? HoverHeight : 0f, 0.93f * deltaTime);
        charizard.transform.position = ground + Vector3.up * heightAboveSurface;
        presentation.SetContactShadow(ground, Mathf.Lerp(1f, 0.35f, heightAboveSurface / HoverHeight));

        if (landing && heightAboveSurface <= 0.001f)
        {
            landing = false;
            if (landingClip != null)
                movementAnimation.CrossFade(landingClip, 0.10f);
            RefreshFlightControls();
            return;
        }

        if (!moving && heightAboveSurface <= 0.001f && landingClip != null && movementAnimation.IsPlaying(landingClip))
            return;

        string clip = (flying || landing) && hoverClip != null ? hoverClip
            : moving && walkClip != null ? walkClip : idleClip;
        if (clip != null && !movementAnimation.IsPlaying(clip))
            movementAnimation.CrossFade(clip, 0.15f);
    }

    private void TakeOff()
    {
        if (phase != Phase.Controlling || flying || landing)
            return;
        flying = true;
        RefreshFlightControls();
    }

    private void Land()
    {
        if (phase != Phase.Controlling || !flying)
            return;
        flying = false;
        landing = true;
        RefreshFlightControls();
    }

    private void RefreshFlightControls()
    {
        bool visible = phase == Phase.Controlling;
        flyButton.gameObject.SetActive(visible);
        landButton.gameObject.SetActive(visible);
        flyButton.interactable = visible && !flying && !landing;
        landButton.interactable = visible && flying;
    }

    private Vector3 FollowSurface(Vector3 position, float deltaTime)
    {
        var down = new Ray(position + Vector3.up * 0.16f, Vector3.down);
        if (raycasts == null || !raycasts.Raycast(down, surfaceHits, TrackableType.PlaneWithinPolygon))
            return position;

        foreach (var hit in surfaceHits)
        {
            if (Mathf.Abs(hit.pose.position.y - position.y) > 0.15f ||
                Vector3.Dot(hit.pose.rotation * Vector3.up, Vector3.up) < 0.9f)
                continue;

            position.y = Mathf.MoveTowards(position.y, hit.pose.position.y, 0.6f * deltaTime);
            break;
        }
        return position;
    }

    private Vector3 HorizontalForward()
    {
        Vector3 forward = Vector3.ProjectOnPlane(arCamera.transform.forward, Vector3.up);
        return forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
    }

    private void UpdateRecallGesture()
    {
        if (!handTracking.TryGetPalm(out var palm, 0.17f) || !palm.IsGripping)
        {
            presentation.HideGripMeter();
            recallGripArmed = true;
            recallGripStart = -1f;
            return;
        }

        if (!recallGripArmed)
            return;

        float now = Time.unscaledTime;
        if (recallGripStart < 0f)
            recallGripStart = now;

        float progress = (now - recallGripStart) / RecallGripDuration;
        presentation.UpdateGripMeter(palm.Viewport, progress);
        if (progress >= 1f)
            StartRecall();
    }

    private void StartRecall()
    {
        if (phase != Phase.Controlling || charizard == null)
            return;

        var palm = handTracking.TryGetPalm(out var trackedPalm)
            ? trackedPalm : new ArHandTracking.Palm(new Vector2(0.66f, 0.43f), 0.45f);
        SpawnBall(palm);
        presentation.ConfirmRecall();
        ballShell.SetOpening(0.22f);

        var bounds = new Bounds(charizard.transform.position + Vector3.up * 0.24f, Vector3.zero);
        foreach (Renderer modelRenderer in charizard.GetComponentsInChildren<Renderer>())
            bounds.Encapsulate(modelRenderer.bounds);

        recallCenterLocal = charizard.transform.InverseTransformPoint(bounds.center);
        recallStartCenter = bounds.center;
        recallGround = charizard.transform.position - Vector3.up * heightAboveSurface;
        recallStartScale = charizard.transform.localScale;
        recallTime = 0f;
        recallImpactPlayed = false;
        if (idleClip != null)
            movementAnimation.CrossFade(idleClip, 0.1f);
        if (recallBeam == null)
            CreateRecallBeam();
        recallBeam.SetPosition(0, ball.transform.position);
        recallBeam.SetPosition(1, ball.transform.position);
        recallBeam.enabled = true;
        SetPhase(Phase.Recalling);
    }

    private void CreateRecallBeam()
    {
        GameObject effect = new GameObject("Recall Beam");
        effect.transform.SetParent(transform, false);
        recallBeam = effect.AddComponent<LineRenderer>();
        recallBeam.sharedMaterial = recallBeamMaterial;
        recallBeam.positionCount = 2;
        recallBeam.useWorldSpace = true;
        recallBeam.alignment = LineAlignment.View;
        recallBeam.textureMode = LineTextureMode.Stretch;
        recallBeam.shadowCastingMode = ShadowCastingMode.Off;
        recallBeam.receiveShadows = false;
        recallBeam.startWidth = 0.043f;
        recallBeam.endWidth = 0.085f;
    }

    private void UpdateRecall(float deltaTime)
    {
        recallTime += deltaTime;
        if (handTracking.TryGetPalm(out var palm))
        {
            ball.transform.position = Vector3.Lerp(ball.transform.position, GetHoldPosition(palm),
                1f - Mathf.Exp(-24f * deltaTime));
        }

        Vector3 source = ball.transform.position + arCamera.transform.forward * 0.04f;
        float pull = Mathf.Clamp01((recallTime - AbsorptionDelay) / AbsorptionDuration);
        float motion = pull * pull;
        Vector3 target = Vector3.Lerp(recallStartCenter, source, motion) +
            Vector3.up * (0.42f * pull * (1f - pull));

        charizard.transform.localScale = recallStartScale * Mathf.Lerp(1f, 0.02f, pull);
        charizard.transform.position += target - charizard.transform.TransformPoint(recallCenterLocal);

        float travel = Mathf.Clamp01(recallTime / BeamTravelDuration);
        float impact = Mathf.Max(0f, 1f - Mathf.Abs(recallTime - BeamTravelDuration) / 0.085f);
        if (!recallImpactPlayed && travel >= 1f)
        {
            recallImpactPlayed = true;
            presentation.PlayRecallImpact(recallStartCenter);
        }
        presentation.SetContactShadow(recallGround, 1f - pull);
        recallBeam.widthMultiplier = (1f + impact * 0.62f) * (1f - pull * 0.85f);
        recallBeam.SetPosition(0, source);
        recallBeam.SetPosition(1, Vector3.Lerp(source, target, travel));
        if (pull < 1f)
            return;

        recallBeam.enabled = false;
        presentation.HideContactShadow();
        ballShell.SetOpening(0f);
        presentation.PlayBallClose(ball.transform.position);
        Destroy(charizard);
        charizard = null;
        movementAnimation = null;
        gestureCooldown = Time.unscaledTime + 0.65f;
        if (handTracking.TryGetPalm(out palm))
            BeginHolding(palm);
        else
            DiscardHeldBall();
    }

    private void DiscardHeldBall()
    {
        Destroy(ball);
        ball = null;
        gestureCooldown = Time.unscaledTime + 0.65f;
        SetPhase(Phase.WaitingForHand);
    }

    private void SetPhase(Phase next)
    {
        phase = next;
        presentation.HideGripMeter();
        ballSelector.SetActive(phase == Phase.WaitingForHand || phase == Phase.Holding);
        RefreshFlightControls();
        throwButton.gameObject.SetActive(phase == Phase.Holding);
        recallButton.gameObject.SetActive(phase == Phase.Controlling);
        joystick.gameObject.SetActive(phase == Phase.Controlling);
        SetInstruction(phase switch
        {
            Phase.Holding => HoldingPrompt,
            Phase.Flying => "Keep the landing spot in view",
            Phase.Opening => "Opening Poké Ball…",
            Phase.Entering => "Charizard is coming out…",
            Phase.Controlling => "Move with the joystick · Grip to recall",
            Phase.Recalling => "Recalling Charizard…",
            _ => "Show your open palm to the rear camera"
        });
    }

    private void SetInstruction(string message)
    {
        if (instruction.text != message)
            instruction.text = message;
    }
}
