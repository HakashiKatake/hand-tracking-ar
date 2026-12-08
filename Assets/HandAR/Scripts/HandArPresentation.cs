using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

public sealed class HandArPresentation : MonoBehaviour
{
    [SerializeField] private Camera arCamera;
    [SerializeField] private Material effectMaterial;
    [SerializeField] private Image gripFill;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip throwSound;
    [SerializeField] private AudioClip impact;
    [SerializeField] private AudioClip release;
    [SerializeField] private AudioClip charizardCry;
    [SerializeField] private AudioClip catchImpact;
    [SerializeField] private AudioClip close;

    private static readonly int Tint = Shader.PropertyToID("_Tint");
    private static readonly int Progress = Shader.PropertyToID("_Progress");
    private static readonly int Burst = Shader.PropertyToID("_Burst");
    private static readonly Color Amber = new(1f, 0.46f, 0.15f);
    private static readonly Color Coral = new(1f, 0.22f, 0.13f);

    private MeshRenderer shadow;
    private MaterialPropertyBlock shadowProperties;

    public void UpdateGripMeter(Vector2 viewport, float fraction)
    {
        var panel = (RectTransform)gripFill.transform.parent;
        var canvas = (RectTransform)panel.parent;
        Vector2 point = arCamera.ViewportToScreenPoint(new Vector3(viewport.x, viewport.y));
        var hud = canvas.GetComponent<Canvas>();
        var uiCamera = hud.renderMode == RenderMode.ScreenSpaceOverlay ? null : hud.worldCamera;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, point, uiCamera, out var local);
        Vector2 inset = Vector2.one * (panel.rect.width * 0.5f + 12f);
        local += new Vector2(42f, 50f);
        panel.anchoredPosition = new Vector2(
            Mathf.Clamp(local.x, canvas.rect.xMin + inset.x, canvas.rect.xMax - inset.x),
            Mathf.Clamp(local.y, canvas.rect.yMin + inset.y, canvas.rect.yMax - inset.y));
        panel.gameObject.SetActive(true);
        gripFill.fillAmount = Mathf.Clamp01(fraction);
    }

    public void HideGripMeter()
    {
        gripFill.transform.parent.gameObject.SetActive(false);
    }

    public void SetContactShadow(Vector3 ground, float opacity)
    {
        if (shadow == null)
        {
            shadow = CreateQuad("Charizard Contact Shadow");
            shadow.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            shadow.transform.localScale = new Vector3(0.58f, 0.44f, 1f);
            shadowProperties = new MaterialPropertyBlock();
        }

        shadow.transform.position = ground + Vector3.up * 0.004f;
        shadowProperties.SetColor(Tint, new Color(0.035f, 0.044f, 0.055f, 0.47f * opacity));
        shadow.SetPropertyBlock(shadowProperties);
        shadow.enabled = opacity > 0.01f;
    }

    public void HideContactShadow()
    {
        if (shadow != null)
            shadow.enabled = false;
    }

    public void PlayBallImpact(Vector3 position)
    {
        audioSource.PlayOneShot(impact);
        StartCoroutine(Flash(position + Vector3.up * 0.012f, Amber, 0.38f, 0.44f, true));
    }

    public void PlayThrow()
    {
        audioSource.PlayOneShot(throwSound);
    }

    public void PlayRelease(Vector3 position)
    {
        audioSource.PlayOneShot(release, 0.75f);
        StartCoroutine(PlayEntranceCry());
        StartCoroutine(Flash(position, Amber, 0.64f, 0.49f, false));
    }

    private IEnumerator PlayEntranceCry()
    {
        yield return new WaitForSeconds(0.16f);
        audioSource.PlayOneShot(charizardCry, 0.85f);
    }

    public void ConfirmRecall()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
            if (vibrator != null && vibrator.Call<bool>("hasVibrator"))
            {
                using var vibrationEffect = new AndroidJavaClass("android.os.VibrationEffect");
                using var tick = vibrationEffect.CallStatic<AndroidJavaObject>("createOneShot", 32L, -1);
                vibrator.Call("vibrate", tick);
            }
        }
        catch (AndroidJavaException error)
        {
            Debug.LogWarning("Recall haptics unavailable: " + error.Message);
        }
#endif
    }

    public void PlayRecallImpact(Vector3 position)
    {
        audioSource.PlayOneShot(catchImpact);
        StartCoroutine(Flash(position, Coral, 0.36f, 0.36f, false));
    }

    public void PlayBallClose(Vector3 position)
    {
        audioSource.PlayOneShot(close);
        StartCoroutine(Flash(position, Amber, 0.13f, 0.23f, false));
    }

    private MeshRenderer CreateQuad(string name)
    {
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = name;
        quad.transform.SetParent(transform, false);
        Destroy(quad.GetComponent<Collider>());
        var renderer = quad.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = effectMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    private IEnumerator Flash(Vector3 position, Color tint, float size, float duration, bool groundAligned)
    {
        MeshRenderer flash = CreateQuad("AR Pulse");
        flash.transform.position = position;
        var properties = new MaterialPropertyBlock();
        properties.SetColor(Tint, tint);
        properties.SetFloat(Burst, 1f);
        float elapsed = 0f;
        while (elapsed < duration)
        {
            float t = elapsed / duration;
            flash.transform.rotation = groundAligned
                ? Quaternion.Euler(90f, 0f, 0f) : arCamera.transform.rotation;
            flash.transform.localScale = Vector3.one * Mathf.Lerp(size * 0.25f, size, Mathf.Sqrt(t));
            properties.SetFloat(Progress, t);
            flash.SetPropertyBlock(properties);
            yield return null;
            elapsed += Time.deltaTime;
        }
        Destroy(flash.gameObject);
    }
}
