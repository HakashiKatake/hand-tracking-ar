package com.arcontroller.hands;

import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.Matrix;
import android.os.SystemClock;

import com.google.mediapipe.framework.image.BitmapImageBuilder;
import com.google.mediapipe.framework.image.MPImage;
import com.google.mediapipe.tasks.components.containers.Landmark;
import com.google.mediapipe.tasks.components.containers.NormalizedLandmark;
import com.google.mediapipe.tasks.core.BaseOptions;
import com.google.mediapipe.tasks.vision.core.RunningMode;
import com.google.mediapipe.tasks.vision.handlandmarker.HandLandmarker;
import com.google.mediapipe.tasks.vision.handlandmarker.HandLandmarkerResult;

import java.nio.ByteBuffer;
import java.util.List;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

public final class HandTracker {
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private volatile boolean busy = true;
    private volatile boolean closed;
    private volatile String error;
    private volatile float[] latest;
    private HandLandmarker landmarker;
    private long previousTimestamp;

    public HandTracker(Context context) {
        Context application = context.getApplicationContext();
        worker.execute(() -> {
            try {
                BaseOptions model = BaseOptions.builder()
                        .setModelAssetPath("hand_landmarker.task").build();
                HandLandmarker.HandLandmarkerOptions options =
                        HandLandmarker.HandLandmarkerOptions.builder()
                                .setBaseOptions(model).setRunningMode(RunningMode.VIDEO)
                                .setNumHands(1).build();
                landmarker = HandLandmarker.createFromOptions(application, options);
            } catch (RuntimeException | LinkageError failure) {
                error = failure.toString();
            } finally {
                busy = false;
            }
        });
    }

    public boolean ready() {
        return !busy && !closed && error == null;
    }

    public String error() {
        return error;
    }

    public synchronized float[] poll() {
        float[] result = latest;
        latest = null;
        return result;
    }

    public synchronized boolean submit(byte[] rgba, int width, int height, int rotation) {
        if (!ready()) return false;
        busy = true;
        worker.execute(() -> detect(rgba, width, height, rotation));
        return true;
    }

    private void detect(byte[] rgba, int width, int height, int rotation) {
        Bitmap raw = null;
        Bitmap oriented = null;
        try {
            raw = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888);
            raw.copyPixelsFromBuffer(ByteBuffer.wrap(rgba));
            Matrix turn = new Matrix();
            turn.setRotate(rotation);
            oriented = Bitmap.createBitmap(raw, 0, 0, width, height, turn, false);
            long timestamp = Math.max(SystemClock.uptimeMillis(), previousTimestamp + 1);
            previousTimestamp = timestamp;
            MPImage image = new BitmapImageBuilder(oriented).build();
            HandLandmarkerResult result;
            try {
                result = landmarker.detectForVideo(image, timestamp);
            } finally {
                image.close();
            }
            synchronized (this) {
                latest = unpack(result, rotation);
            }
        } catch (RuntimeException | LinkageError failure) {
            error = failure.toString();
        } finally {
            if (oriented != null && oriented != raw) oriented.recycle();
            if (raw != null) raw.recycle();
            busy = false;
        }
    }

    private static float[] unpack(HandLandmarkerResult result, int rotation) {
        if (result.landmarks().isEmpty()) return new float[0];
        List<NormalizedLandmark> points = result.landmarks().get(0);
        List<Landmark> world = result.worldLandmarks().isEmpty() ? null : result.worldLandmarks().get(0);
        int imageLength = points.size() * 2;
        float[] output = new float[imageLength + (world == null ? 0 : world.size() * 3)];
        for (int i = 0; i < points.size(); i++) {
            float x = points.get(i).x();
            float y = points.get(i).y();
            // Undo the bitmap rotation to return original camera image coordinates.
            switch (Math.floorMod(rotation, 360)) {
                case 90: output[2 * i] = y; output[2 * i + 1] = 1 - x; break;
                case 180: output[2 * i] = 1 - x; output[2 * i + 1] = 1 - y; break;
                case 270: output[2 * i] = 1 - y; output[2 * i + 1] = x; break;
                default: output[2 * i] = x; output[2 * i + 1] = y; break;
            }
        }
        if (world != null) {
            // Grip detection uses joint angles, so the model's world axes can stay as reported.
            for (int i = 0; i < world.size(); i++) {
                Landmark joint = world.get(i);
                int offset = imageLength + i * 3;
                output[offset] = joint.x();
                output[offset + 1] = joint.y();
                output[offset + 2] = joint.z();
            }
        }
        return output;
    }

    public synchronized void close() {
        if (closed) return;
        closed = true;
        worker.execute(() -> {
            if (landmarker != null) landmarker.close();
        });
        worker.shutdown();
    }
}
