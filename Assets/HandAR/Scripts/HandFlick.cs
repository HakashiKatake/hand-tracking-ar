using System.Collections.Generic;
using UnityEngine;

internal sealed class HandFlick
{
    private const float Window = 0.24f;
    private readonly Queue<Sample> samples = new(8);
    private float lastSampleTime = float.NegativeInfinity;
    private float dropoutCandidateTime = float.NegativeInfinity;
    private Vector2 dropoutDirection;

    private readonly struct Sample
    {
        public readonly ArHandTracking.Palm Palm;
        public readonly float Time;

        public Sample(ArHandTracking.Palm palm, float time)
        {
            Palm = palm;
            Time = time;
        }
    }

    public void Reset()
    {
        samples.Clear();
        lastSampleTime = dropoutCandidateTime = float.NegativeInfinity;
        dropoutDirection = Vector2.zero;
    }

    public bool AddSample(ArHandTracking.Palm palm, float time, out Vector2 direction)
    {
        direction = Vector2.zero;
        if (time <= lastSampleTime)
            return false;

        lastSampleTime = time;
        while (samples.Count > 0 && time - samples.Peek().Time > Window)
            samples.Dequeue();

        if (palm.IsGripping)
            dropoutCandidateTime = float.NegativeInfinity;
        else
        {
            foreach (var start in samples)
            {
                float interval = time - start.Time;
                if (interval < 0.043f)
                    continue;

                Vector2 delta = palm.Viewport - start.Palm.Viewport;
                float depth = palm.Depth - start.Palm.Depth;
                bool upward = delta.y >= 0.044f && delta.y / interval >= 0.32f;
                bool outward = !start.Palm.IsGripping && depth >= 0.052f && depth / interval >= 0.37f;
                bool sideFlick = Mathf.Abs(delta.x) >= 0.090f && Mathf.Abs(delta.x) / interval >= 0.80f;
                if (upward || outward || sideFlick)
                {
                    direction = delta;
                    return true;
                }

                // A fast motion partly visible at the edge can lose its final camera sample.
                bool movingOutOfView = (palm.Viewport.y > 0.8f && delta.y > 0.027f && delta.y / interval > 0.44f) ||
                    ((palm.Viewport.x < 0.15f && delta.x < -0.046f || palm.Viewport.x > 0.85f && delta.x > 0.046f) &&
                        Mathf.Abs(delta.x) / interval > 0.68f);
                if (movingOutOfView)
                {
                    dropoutCandidateTime = time;
                    dropoutDirection = delta;
                }
            }
        }

        samples.Enqueue(new Sample(palm, time));
        return false;
    }

    public bool TryFinishOnTrackingLoss(float now, out Vector2 direction)
    {
        direction = dropoutDirection;
        return now - dropoutCandidateTime <= 0.23f;
    }
}
