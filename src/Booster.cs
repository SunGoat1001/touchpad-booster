using System;
using System.Threading;
using System.Windows.Forms;

namespace TouchpadBooster
{
    /// <summary>
    /// The speed engine.
    ///
    /// Windows applies its own touchpad speed and acceleration first. A low-level mouse hook
    /// then sees each finished cursor move, multiplies it by the boost factor and places the
    /// cursor itself. Fractions of a pixel are carried over to the next move, so small
    /// movements are not lost and the cursor stays smooth.
    ///
    /// To boost only the touchpad, the engine also listens to the precision touchpad's raw
    /// HID reports. A cursor move is treated as coming from the touchpad when the touchpad
    /// reported a finger within the last few milliseconds. A mouse moved while the touchpad
    /// is idle is left alone.
    /// </summary>
    internal sealed class Booster : IDisposable
    {
        public sealed class Config
        {
            public bool Enabled;
            public double Boost;        // 1.0 .. 8.0
            public double Threshold;    // px per event where full boost is reached; 0 = flat boost
            public bool TouchpadOnly;
        }

        // A cursor move counts as a touchpad move if the touchpad reported within this window.
        private const int TouchpadWindowMs = 90;
        // After this much idle time, start a fresh stroke (clear carried fractions and smoothing).
        private const int StrokeGapMs = 120;
        // Larger single jumps are teleports (remote desktop, warping apps): never scale them.
        private const int MaxJumpPx = 600;

        private volatile Config config = new Config { Enabled = true, Boost = 2.0, Threshold = 6, TouchpadOnly = true };

        private Thread thread;
        private MessageWindow window;
        private IntPtr hook = IntPtr.Zero;
        private Native.LowLevelMouseProc hookProc; // kept as a field so the GC never collects it
        private System.Windows.Forms.Timer watchdog;
        private readonly ManualResetEvent ready = new ManualResetEvent(false);

        // Written and read on the engine thread only (the hook and WM_INPUT both run there).
        private int lastHookTick;
        private int lastRawMouseTick;
        private int lastBoostTick;
        private double accX, accY;
        private double smoothSpeed = -1;

        // Read from the UI thread for the status line.
        private volatile int lastTouchpadTick = Environment.TickCount - 100000;
        private volatile bool touchpadEverSeen;
        private volatile bool hookInstalled;

        public bool HookInstalled { get { return hookInstalled; } }
        public bool TouchpadEverSeen { get { return touchpadEverSeen; } }

        public bool TouchpadActive
        {
            get { return unchecked(Environment.TickCount - lastTouchpadTick) < 400; }
        }

        public void Apply(Config c)
        {
            config = c;
        }

        public void Start()
        {
            thread = new Thread(ThreadMain);
            thread.Name = "TouchpadBooster engine";
            thread.IsBackground = true;
            thread.Priority = ThreadPriority.Highest;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.WaitOne(5000);
        }

        private void ThreadMain()
        {
            // Work in true physical pixels on every monitor, whatever the display scaling.
            try { Native.SetThreadDpiAwarenessContext(Native.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); }
            catch (EntryPointNotFoundException) { }

            window = new MessageWindow(this);
            RegisterRawInput(window.Handle);
            InstallHook();

            watchdog = new System.Windows.Forms.Timer();
            watchdog.Interval = 2000;
            watchdog.Tick += delegate { CheckHookAlive(); };
            watchdog.Start();

            ready.Set();
            Application.Run();

            watchdog.Stop();
            RemoveHook();
            window.DestroyHandle();
        }

        private static void RegisterRawInput(IntPtr hwnd)
        {
            var devices = new Native.RAWINPUTDEVICE[2];
            devices[0].usUsagePage = Native.HID_USAGE_PAGE_DIGITIZER;
            devices[0].usUsage = Native.HID_USAGE_DIGITIZER_TOUCH_PAD;
            devices[0].dwFlags = Native.RIDEV_INPUTSINK;
            devices[0].hwndTarget = hwnd;
            devices[1].usUsagePage = Native.HID_USAGE_PAGE_GENERIC;
            devices[1].usUsage = Native.HID_USAGE_GENERIC_MOUSE;
            devices[1].dwFlags = Native.RIDEV_INPUTSINK;
            devices[1].hwndTarget = hwnd;
            unsafe
            {
                Native.RegisterRawInputDevices(devices, 2, (uint)sizeof(Native.RAWINPUTDEVICE));
            }
        }

        private void InstallHook()
        {
            hookProc = HookCallback;
            hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, hookProc, Native.GetModuleHandle(null), 0);
            hookInstalled = hook != IntPtr.Zero;
            lastHookTick = Environment.TickCount;
        }

        private void RemoveHook()
        {
            if (hook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero;
            }
            hookInstalled = false;
        }

        // Windows silently drops a low-level hook that ever answers too slowly (for example
        // while the PC is under heavy load). If raw mouse input keeps arriving but the hook
        // has gone quiet, put the hook back.
        private void CheckHookAlive()
        {
            int now = Environment.TickCount;
            bool recentInput = unchecked(now - lastRawMouseTick) < 3000;
            bool hookQuiet = unchecked(lastRawMouseTick - lastHookTick) > 1000;
            if (hook == IntPtr.Zero || (recentInput && hookQuiet))
            {
                RemoveHook();
                InstallHook();
            }
        }

        private void OnRawInput(IntPtr hRawInput)
        {
            Native.RAWINPUTHEADER header;
            unsafe
            {
                uint size = (uint)sizeof(Native.RAWINPUTHEADER);
                if (Native.GetRawInputData(hRawInput, Native.RID_HEADER, &header, ref size, (uint)sizeof(Native.RAWINPUTHEADER)) == unchecked((uint)-1))
                    return;
            }
            int now = Environment.TickCount;
            if (header.dwType == Native.RIM_TYPEHID)
            {
                lastTouchpadTick = now;
                touchpadEverSeen = true;
            }
            else if (header.dwType == Native.RIM_TYPEMOUSE)
            {
                lastRawMouseTick = now;
            }
        }

        private unsafe IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            int now = Environment.TickCount;
            lastHookTick = now;

            if (nCode >= 0 && wParam.ToInt64() == Native.WM_MOUSEMOVE)
            {
                Config c = config;
                if (c.Enabled && c.Boost > 1.001)
                {
                    var info = (Native.MSLLHOOKSTRUCT*)lParam;
                    bool injected = (info->flags & (Native.LLMHF_INJECTED | Native.LLMHF_LOWER_IL_INJECTED)) != 0;
                    bool penOrTouch = ((ulong)info->dwExtraInfo.ToInt64() & Native.SIGNATURE_MASK) == Native.MI_WP_SIGNATURE;
                    bool fromTouchpad = unchecked(now - lastTouchpadTick) < TouchpadWindowMs;

                    if (!injected && !penOrTouch && (fromTouchpad || !c.TouchpadOnly))
                    {
                        Native.POINT cur;
                        if (Native.GetCursorPos(out cur))
                        {
                            int dx = info->pt.X - cur.X;
                            int dy = info->pt.Y - cur.Y;
                            if ((dx != 0 || dy != 0) && Math.Abs(dx) < MaxJumpPx && Math.Abs(dy) < MaxJumpPx)
                            {
                                MoveBoosted(c, cur, dx, dy, now);
                                return new IntPtr(1); // we placed the cursor ourselves
                            }
                        }
                    }
                }
            }
            return Native.CallNextHookEx(hook, nCode, wParam, lParam);
        }

        private void MoveBoosted(Config c, Native.POINT cur, int dx, int dy, int now)
        {
            if (unchecked(now - lastBoostTick) > StrokeGapMs)
            {
                accX = 0;
                accY = 0;
                smoothSpeed = -1;
            }
            lastBoostTick = now;

            // Lightly smoothed speed, so the gain does not flicker between neighbouring events.
            double speed = Math.Sqrt(dx * dx + dy * dy);
            smoothSpeed = smoothSpeed < 0 ? speed : smoothSpeed + 0.5 * (speed - smoothSpeed);

            double gain = Gain(c, smoothSpeed);
            accX += dx * gain;
            accY += dy * gain;
            int mx = (int)accX; // truncate toward zero, keep the fraction for the next move
            int my = (int)accY;
            accX -= mx;
            accY -= my;

            if (mx != 0 || my != 0)
                Native.SetCursorPos(cur.X + mx, cur.Y + my);
        }

        /// <summary>
        /// Boost factor for a given speed (pixels per input event). With precision off the boost
        /// is flat. With precision on, slow movements stay close to 1x and the boost ramps up
        /// smoothly (smoothstep) to full strength at the threshold speed. Output speed always
        /// rises with input speed, so the cursor never feels like it stalls or jumps.
        /// </summary>
        public static double Gain(Config c, double speed)
        {
            if (c.Threshold <= 0) return c.Boost;
            double t = speed / c.Threshold;
            if (t >= 1) return c.Boost;
            double ramp = t * t * (3 - 2 * t);
            return 1 + (c.Boost - 1) * ramp;
        }

        public void Dispose()
        {
            if (window != null && window.Handle != IntPtr.Zero)
                Native.PostMessage(window.Handle, MessageWindow.WM_STOP, IntPtr.Zero, IntPtr.Zero);
            if (thread != null)
                thread.Join(2000);
        }

        /// <summary>
        /// Detects whether this PC has a Windows Precision Touchpad (HID digitizer, touch pad usage).
        /// </summary>
        public static bool PrecisionTouchpadPresent()
        {
            try
            {
                uint count = 0;
                uint itemSize;
                unsafe { itemSize = (uint)sizeof(Native.RAWINPUTDEVICELIST); }
                Native.GetRawInputDeviceList(null, ref count, itemSize);
                if (count == 0) return false;
                var list = new Native.RAWINPUTDEVICELIST[count];
                if (Native.GetRawInputDeviceList(list, ref count, itemSize) == unchecked((uint)-1)) return false;
                foreach (var d in list)
                {
                    if (d.dwType != Native.RIM_TYPEHID) continue;
                    var info = new Native.RID_DEVICE_INFO();
                    info.cbSize = 32;
                    uint size = 32;
                    if (Native.GetRawInputDeviceInfo(d.hDevice, Native.RIDI_DEVICEINFO, ref info, ref size) == unchecked((uint)-1)) continue;
                    if (info.hidUsagePage == Native.HID_USAGE_PAGE_DIGITIZER && info.hidUsage == Native.HID_USAGE_DIGITIZER_TOUCH_PAD)
                        return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        private sealed class MessageWindow : NativeWindow
        {
            public const int WM_STOP = Native.WM_APP + 1;
            private readonly Booster owner;

            public MessageWindow(Booster owner)
            {
                this.owner = owner;
                var cp = new CreateParams();
                cp.Parent = Native.HWND_MESSAGE;
                cp.Caption = "TouchpadBoosterEngine";
                CreateHandle(cp);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == Native.WM_INPUT)
                {
                    owner.OnRawInput(m.LParam);
                }
                else if (m.Msg == WM_STOP)
                {
                    Application.ExitThread();
                    return;
                }
                base.WndProc(ref m); // DefWindowProc cleans up the raw input buffer
            }
        }
    }
}
