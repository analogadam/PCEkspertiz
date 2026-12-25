using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace PCEkspertiz.Probe
{
    /// <summary>
    /// WH_KEYBOARD_LL kancası. Kendi iş parçacığında çalışır: arayüz meşgulken Windows'un kancayı
    /// zaman aşımıyla düşürmesini önler. Süreç ölürse Windows kancayı kendisi kaldırır.
    /// </summary>
    public sealed class KeyboardHook : IDisposable
    {
        delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        struct KBDLL { public int vk, scan, flags, time; public IntPtr extra; }

        [StructLayout(LayoutKind.Sequential)]
        struct MSG { public IntPtr hwnd; public uint msg; public IntPtr w, l; public uint time; public int x, y; }

        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr hwnd, uint a, uint b);
        [DllImport("user32.dll")] static extern bool PeekMessage(out MSG m, IntPtr hwnd, uint a, uint b, uint remove);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);

        readonly HashSet<int> _held = new HashSet<int>();
        HookProc _proc; // GC toplamasın
        IntPtr _hook;
        uint _threadId;
        Thread _thread;

        /// <summary>Pencere öndeyken true. false iken tuşlar olduğu gibi geçer.</summary>
        public volatile bool Capture = true;

        /// <summary>vk, tarama kodu, extended, basıldı mı. Kanca iş parçacığından gelir; dinleyici hemen dönmeli.</summary>
        public event Action<int, int, bool, bool> Key;

        /// <summary>Esc <see cref="ExitHoldMs"/> boyunca basılı tutuldu. Fare olmadan çıkış yolu; zamanlayıcı iş parçacığından gelir.</summary>
        public event Action ExitHeld;
        public int ExitHoldMs = 2000;
        const int VkEscape = 0x1B;
        Timer _exit; // _held kilidiyle korunur

        // Tuş yinelemesine güvenmez: yineleme kapalı olabilir ya da başka tuşa basılınca durur.
        void ArmExit()
        {
            CancelExit();
            Timer t = null;
            t = new Timer(_ =>
            {
                lock (_held)
                {
                    if (_exit != t) return; // bu arada bırakıldı
                    CancelExit();
                    if (!Capture) return;
                }
                ExitHeld?.Invoke();
            }, null, Timeout.Infinite, Timeout.Infinite);
            _exit = t;
            t.Change(ExitHoldMs, Timeout.Infinite);
        }

        void CancelExit() { _exit?.Dispose(); _exit = null; }

        public bool Start()
        {
            if (_thread != null) return true;
            bool ok = false;
            using (var ready = new ManualResetEvent(false))
            {
                _thread = new Thread(() =>
                {
                    _threadId = GetCurrentThreadId();
                    PeekMessage(out _, IntPtr.Zero, 0, 0, 0); // ileti kuyruğunu oluştur
                    _proc = Proc;
                    _hook = SetWindowsHookEx(13, _proc, GetModuleHandle(null), 0);
                    ok = _hook != IntPtr.Zero;
                    ready.Set();
                    try { if (ok) while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { } }
                    finally { Unhook(); }
                }) { IsBackground = true, Name = "KlavyeKancasi" };
                _thread.Start();
                ready.WaitOne();
            }
            if (!ok) _thread = null;
            return ok;
        }

        public bool Installed => _hook != IntPtr.Zero;

        void Unhook()
        {
            var h = Interlocked.Exchange(ref _hook, IntPtr.Zero);
            if (h != IntPtr.Zero) UnhookWindowsHookEx(h);
        }

        public void Stop()
        {
            lock (_held) CancelExit();
            var t = _thread;
            if (t == null) return;
            _thread = null;
            Capture = false;
            PostThreadMessage(_threadId, 0x0012, IntPtr.Zero, IntPtr.Zero); // WM_QUIT
            if (t != Thread.CurrentThread) t.Join(1000);
            Unhook();
            lock (_held) _held.Clear();
        }

        public void Dispose() => Stop();

        IntPtr Proc(int code, IntPtr w, IntPtr l)
        {
            if (code == 0)
            {
                try
                {
                    var k = (KBDLL)Marshal.PtrToStructure(l, typeof(KBDLL));
                    if (Handle(k.vk, k.scan, k.flags)) return (IntPtr)1;
                }
                catch (Exception) { /* kanca içinden istisna kaçmamalı */ }
            }
            return CallNextHookEx(_hook, code, w, l);
        }

        /// <returns>true: tuşun asıl işlevi bastırılır.</returns>
        public bool Handle(int vk, int scan, int flags)
        {
            bool ext = (flags & 1) != 0, up = (flags & 0x80) != 0;
            int id = vk | (scan << 9) | (ext ? 0x100 : 0);
            lock (_held)
            {
                if (up)
                {
                    // Basılışını biz yutmadıysak bırakılışını da geçir; yoksa tuş sistemde basılı kalır.
                    // Yuttuysak, pencere artık önde olmasa da bırakılışını yut.
                    if (vk == VkEscape) CancelExit();
                    if (!_held.Remove(id)) return false;
                }
                else
                {
                    if (!Capture) return false;
                    if (!_held.Add(id)) return true; // otomatik yineleme
                    if (vk == VkEscape) ArmExit();
                }
            }
            Key?.Invoke(vk, scan, ext, !up);
            return true;
        }
    }
}
