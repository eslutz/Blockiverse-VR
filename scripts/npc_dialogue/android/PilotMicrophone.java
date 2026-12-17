package dev.blockiverse.pilot;

import android.media.AudioFormat;
import android.media.AudioRecord;
import android.media.MediaRecorder;
import android.media.audiofx.AcousticEchoCanceler;
import android.media.audiofx.AudioEffect;
import android.media.audiofx.NoiseSuppressor;
import java.util.Arrays;

/** Only attached to invited solo Talk sessions. No recorder thread or audio files. */
public final class PilotMicrophone {
    private static final int RATE = 16000;
    private final short[] frame = new short[RATE / 50];
    private int filled;
    private AudioRecord record;
    private AcousticEchoCanceler echo;
    private NoiseSuppressor noise;
    private boolean cleaned;

    public PilotMicrophone() {
        int format = AudioFormat.ENCODING_PCM_16BIT;
        int channels = AudioFormat.CHANNEL_IN_MONO;
        int size = AudioRecord.getMinBufferSize(RATE, channels, format);
        if (size <= 0) throw new IllegalStateException("No voice input.");
        try {
            record = new AudioRecord(MediaRecorder.AudioSource.VOICE_COMMUNICATION,
                    RATE, channels, format, Math.max(size * 2, RATE));
            if (record.getState() != AudioRecord.STATE_INITIALIZED)
                throw new IllegalStateException("Voice input unavailable.");
            int session = record.getAudioSessionId();
            try {
                if (AcousticEchoCanceler.isAvailable()) {
                    echo = AcousticEchoCanceler.create(session);
                    if (echo != null) {
                        if (!echo.getEnabled()) echo.setEnabled(true);
                        cleaned = echo.getEnabled();
                    }
                }
            } catch (RuntimeException unavailable) { cleaned = false; }
            try {
                if (NoiseSuppressor.isAvailable()) {
                    noise = NoiseSuppressor.create(session);
                    if (noise != null && !noise.getEnabled()) noise.setEnabled(true);
                }
            } catch (RuntimeException unavailable) { /* Optional device effect. */ }
            record.startRecording();
            if (record.getRecordingState() != AudioRecord.RECORDSTATE_RECORDING)
                throw new IllegalStateException("Voice input failed to start.");
        } catch (RuntimeException error) {
            close();
            throw error;
        }
    }

    public boolean hasEchoControl() { return cleaned; }

    public short[] poll() {
        int n = record.read(frame, filled, frame.length - filled, AudioRecord.READ_NON_BLOCKING);
        if (n < 0) throw new IllegalStateException("Voice input disconnected.");
        filled += n;
        if (filled < frame.length) return null;
        filled = 0;
        return frame;
    }

    private static void release(AudioEffect effect) {
        if (effect != null) {
            try { effect.release(); } catch (RuntimeException ignored) { }
        }
    }

    public void close() {
        Arrays.fill(frame, (short) 0);
        filled = 0;
        if (record != null) {
            try { record.stop(); } catch (RuntimeException ignored) { }
            release(noise);
            release(echo);
            record.release();
            record = null;
        }
    }
}
