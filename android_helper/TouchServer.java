import android.hardware.input.InputManager;
import android.os.SystemClock;
import android.view.InputDevice;
import android.view.InputEvent;
import android.view.MotionEvent;

import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.lang.reflect.Method;

public class TouchServer {
    private static final int MAX_SLOTS = 16;

    private static final boolean[] active = new boolean[MAX_SLOTS];
    private static final float[] posX = new float[MAX_SLOTS];
    private static final float[] posY = new float[MAX_SLOTS];

    private static long downTime = 0;
    private static InputManager inputManager;
    private static Method injectMethod;
    private static Method setDisplayIdMethod;

    public static void main(String[] args) {
        try {
            Method getInstance = InputManager.class.getMethod("getInstance");
            inputManager = (InputManager) getInstance.invoke(null);
            injectMethod = InputManager.class.getMethod("injectInputEvent", InputEvent.class, int.class);
            try {
                setDisplayIdMethod = MotionEvent.class.getMethod("setDisplayId", int.class);
            } catch (Throwable ignored) {}

            System.out.println("READY");
            System.out.flush();

            BufferedReader reader = new BufferedReader(new InputStreamReader(System.in));
            String line;
            while ((line = reader.readLine()) != null) {
                line = line.trim();
                if (line.isEmpty()) continue;
                if (line.equals("exit")) break;

                try {
                    handleCommand(line);
                } catch (Throwable t) {
                    System.err.println("ERR: " + t.getMessage());
                }
            }
        } catch (Throwable t) {
            t.printStackTrace();
            System.exit(1);
        }
    }

    private static void handleCommand(String line) throws Exception {
        String[] parts = line.split("\\s+");
        String cmd = parts[0];

        if (cmd.equals("d") && parts.length >= 4) {
            int slot = Integer.parseInt(parts[1]);
            float x = Float.parseFloat(parts[2]);
            float y = Float.parseFloat(parts[3]);
            pointerDown(slot, x, y);
        } else if (cmd.equals("m") && parts.length >= 4) {
            int slot = Integer.parseInt(parts[1]);
            float x = Float.parseFloat(parts[2]);
            float y = Float.parseFloat(parts[3]);
            pointerMove(slot, x, y);
        } else if (cmd.equals("u") && parts.length >= 2) {
            int slot = Integer.parseInt(parts[1]);
            pointerUp(slot);
        } else if (cmd.equals("c")) {
            clearAll();
        }
    }

    private static int countActive() {
        int count = 0;
        for (int i = 0; i < MAX_SLOTS; i++) {
            if (active[i]) count++;
        }
        return count;
    }

    private static synchronized void pointerDown(int slot, float x, float y) throws Exception {
        if (slot < 0 || slot >= MAX_SLOTS) return;

        long now = SystemClock.uptimeMillis();
        if (active[slot]) {
            posX[slot] = x;
            posY[slot] = y;
            inject(MotionEvent.ACTION_MOVE, now);
            return;
        }

        int prevCount = countActive();
        active[slot] = true;
        posX[slot] = x;
        posY[slot] = y;

        if (prevCount == 0) {
            downTime = now;
            inject(MotionEvent.ACTION_DOWN, now);
        } else {
            int ptrIndex = getPointerIndex(slot);
            int action = MotionEvent.ACTION_POINTER_DOWN | (ptrIndex << MotionEvent.ACTION_POINTER_INDEX_SHIFT);
            inject(action, now);
        }
    }

    private static synchronized void pointerMove(int slot, float x, float y) throws Exception {
        if (slot < 0 || slot >= MAX_SLOTS || !active[slot]) return;
        posX[slot] = x;
        posY[slot] = y;
        long now = SystemClock.uptimeMillis();
        inject(MotionEvent.ACTION_MOVE, now);
    }

    private static synchronized void pointerUp(int slot) throws Exception {
        if (slot < 0 || slot >= MAX_SLOTS || !active[slot]) return;

        long now = SystemClock.uptimeMillis();
        int count = countActive();
        if (count == 1) {
            inject(MotionEvent.ACTION_UP, now);
            active[slot] = false;
        } else {
            int ptrIndex = getPointerIndex(slot);
            int action = MotionEvent.ACTION_POINTER_UP | (ptrIndex << MotionEvent.ACTION_POINTER_INDEX_SHIFT);
            inject(action, now);
            active[slot] = false;
        }
    }

    private static synchronized void clearAll() throws Exception {
        for (int i = 0; i < MAX_SLOTS; i++) {
            if (active[i]) {
                pointerUp(i);
            }
        }
    }

    private static int getPointerIndex(int slot) {
        int idx = 0;
        for (int i = 0; i < slot; i++) {
            if (active[i]) idx++;
        }
        return idx;
    }

    private static void inject(int action, long eventTime) throws Exception {
        int count = countActive();
        if (count == 0) return;

        MotionEvent.PointerProperties[] props = new MotionEvent.PointerProperties[count];
        MotionEvent.PointerCoords[] coords = new MotionEvent.PointerCoords[count];

        int idx = 0;
        for (int i = 0; i < MAX_SLOTS; i++) {
            if (!active[i]) continue;

            MotionEvent.PointerProperties p = new MotionEvent.PointerProperties();
            p.id = i;
            p.toolType = MotionEvent.TOOL_TYPE_FINGER;
            props[idx] = p;

            MotionEvent.PointerCoords c = new MotionEvent.PointerCoords();
            c.x = posX[i];
            c.y = posY[i];
            c.pressure = 1.0f;
            c.size = 1.0f;
            coords[idx] = c;

            idx++;
        }

        MotionEvent ev = MotionEvent.obtain(
                downTime,
                eventTime,
                action,
                count,
                props,
                coords,
                0,
                0,
                1.0f,
                1.0f,
                0,
                0,
                InputDevice.SOURCE_TOUCHSCREEN,
                0
        );
        try {
            if (setDisplayIdMethod != null) {
                setDisplayIdMethod.invoke(ev, 0);
            }
            injectMethod.invoke(inputManager, ev, 0);
        } finally {
            ev.recycle();
        }
    }
}
