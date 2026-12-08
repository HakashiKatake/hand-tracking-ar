using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public sealed class ArHandTracking : MonoBehaviour
{
    private const int HandJointCount = 21;
    private const int ImageCoordinateCount = HandJointCount * 2;

    [SerializeField] private ARCameraManager arCamera;

    public readonly struct Palm
    {
        public readonly Vector2 Viewport;
        public readonly float Depth;
        public readonly bool IsGripping;

        public Palm(Vector2 viewport, float depth, bool isGripping = false)
        {
            Viewport = viewport;
            Depth = depth;
            IsGripping = isGripping;
        }
    }

    public bool TryGetPalm(out Palm palm, float maxAge = 0.32f)
    {
        palm = latestPalm;
        return Time.unscaledTime - sampleTime < maxAge;
    }

    public string Error { get; private set; }
    public float PalmSampleTime => sampleTime;

    private Palm latestPalm;
    private float sampleTime = float.NegativeInfinity;

    private static bool DetectGrip(float[] points)
    {
        if (points.Length < ImageCoordinateCount + HandJointCount * 3)
            return false;

        int curledFingers = 0;
        // Index, middle, ring and little finger each occupy four consecutive joints.
        for (int knuckle = 5; knuckle <= 17; knuckle += 4)
        {
            Vector3 first = WorldJoint(points, knuckle + 1) - WorldJoint(points, knuckle);
            Vector3 rest = WorldJoint(points, knuckle + 3) - WorldJoint(points, knuckle + 1);
            if (first.sqrMagnitude > 0.000001f && rest.sqrMagnitude > 0.000001f &&
                Vector3.Dot(first.normalized, rest.normalized) < 0.5f)
                curledFingers++;
        }
        return curledFingers >= 3;
    }

    private static Vector3 WorldJoint(float[] points, int joint)
    {
        int offset = ImageCoordinateCount + joint * 3;
        return new Vector3(points[offset], points[offset + 1], points[offset + 2]);
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private AndroidJavaObject tracker;
    private NativeArray<byte> pixels;
    private byte[] managedPixels;
    private Matrix4x4 imageToViewport;
    private float nextFrame;

    private void OnEnable()
    {
        try
        {
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            tracker = new AndroidJavaObject("com.arcontroller.hands.HandTracker", activity);
            arCamera.frameReceived += OnCameraFrame;
        }
        catch (AndroidJavaException error)
        {
            Error = error.Message;
            Debug.LogException(error);
        }
    }

    private void OnDisable()
    {
        arCamera.frameReceived -= OnCameraFrame;
        if (tracker != null)
        {
            tracker.Call("close");
            tracker.Dispose();
            tracker = null;
        }

        if (pixels.IsCreated)
            pixels.Dispose();
        sampleTime = float.NegativeInfinity;
    }

    private void OnCameraFrame(ARCameraFrameEventArgs frame)
    {
        if (tracker == null || Error != null)
            return;

        try
        {
            Error = tracker.Call<string>("error");
            if (Error != null)
            {
                Debug.LogError("Hand tracking: " + Error);
                return;
            }

            var landmarks = tracker.Call<float[]>("poll");
            if (landmarks != null)
                ReadPalm(landmarks);

            if (Time.unscaledTime < nextFrame || !tracker.Call<bool>("ready") ||
                !frame.displayMatrix.HasValue || !arCamera.TryAcquireLatestCpuImage(out var image))
                return;

            using (image)
            {
                nextFrame = Time.unscaledTime + 0.065f;
                Submit(image, frame.displayMatrix.Value);
            }
        }
        catch (AndroidJavaException error)
        {
            Error = error.Message;
            Debug.LogException(error);
        }
    }

    private void Submit(XRCpuImage image, Matrix4x4 displayMatrix)
    {
        const int width = 384;
        int height = Mathf.Max(2, Mathf.RoundToInt(width * (float)image.height / image.width));
        var parameters = new XRCpuImage.ConversionParams(image, TextureFormat.RGBA32)
        {
            outputDimensions = new Vector2Int(width, height)
        };
        int size = image.GetConvertedDataSize(parameters);
        if (!pixels.IsCreated || pixels.Length != size)
        {
            if (pixels.IsCreated)
                pixels.Dispose();
            pixels = new NativeArray<byte>(size, Allocator.Persistent);
            managedPixels = new byte[size];
        }

        image.Convert(parameters, new NativeSlice<byte>(pixels));
        pixels.CopyTo(managedPixels);

        // ARCore supplies the same row-vector UV transform used by its camera background shader.
        Matrix4x4 viewportToImage = displayMatrix.transpose;
        Vector4 right = viewportToImage * new Vector4(1, 0, 0, 0);
        int rotation = -90 * Mathf.RoundToInt(Mathf.Atan2(right.y, right.x) * Mathf.Rad2Deg / 90f);
        if (tracker.Call<bool>("submit", managedPixels, width, height, rotation))
            imageToViewport = viewportToImage.inverse;
    }

    private void ReadPalm(float[] points)
    {
        if (points.Length < ImageCoordinateCount)
        {
            sampleTime = float.NegativeInfinity;
            return;
        }

        Vector2 wrist = ViewportPoint(points, 0);
        Vector2 index = ViewportPoint(points, 5);
        Vector2 middle = ViewportPoint(points, 9);
        Vector2 pinky = ViewportPoint(points, 17);
        Vector2 center = (wrist + index + middle + pinky) * 0.25f;
        if (center.x < -0.05f || center.x > 1.05f || center.y < -0.05f || center.y > 1.05f)
        {
            sampleTime = float.NegativeInfinity;
            return;
        }

        var camera = arCamera.GetComponent<Camera>();
        Vector3 indexRay = camera.ViewportToWorldPoint(new Vector3(index.x, index.y, 1f));
        Vector3 pinkyRay = camera.ViewportToWorldPoint(new Vector3(pinky.x, pinky.y, 1f));
        Vector3 wristRay = camera.ViewportToWorldPoint(new Vector3(wrist.x, wrist.y, 1f));
        Vector3 middleRay = camera.ViewportToWorldPoint(new Vector3(middle.x, middle.y, 1f));
        // Estimate depth from both palm axes so a turned palm still has a usable measurement.
        float span = Mathf.Max(Vector3.Distance(indexRay, pinkyRay) / 0.075f,
            Vector3.Distance(wristRay, middleRay) / 0.095f);
        latestPalm = new Palm(center, Mathf.Clamp(1f / Mathf.Max(span, 0.01f), 0.22f, 0.85f), DetectGrip(points));
        sampleTime = Time.unscaledTime;
    }

    private Vector2 ViewportPoint(float[] points, int index)
    {
        Vector4 viewport = imageToViewport * new Vector4(points[index * 2], points[index * 2 + 1], 1f, 0f);
        return new Vector2(viewport.x, viewport.y);
    }
#elif UNITY_EDITOR
    private void Update()
    {
        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (mouse == null || !mouse.rightButton.isPressed)
            return;

        var point = mouse.position.ReadValue();
        bool grip = UnityEngine.InputSystem.Keyboard.current?.leftShiftKey.isPressed == true;
        latestPalm = new Palm(new Vector2(point.x / Screen.width, point.y / Screen.height), 0.45f, grip);
        sampleTime = Time.unscaledTime;
    }
#endif
}
