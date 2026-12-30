// Windows PowerShell 5.1. Limit this runner's editor and its descendants,
// including Burst compilers that were running before a player was opened.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Daka
{
    public sealed class MirrorCpuBudget : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Limits
        {
            public long PerProcessUserTime, PerJobUserTime;
            public uint Flags;
            public UIntPtr MinWorkingSet, MaxWorkingSet;
            public uint ActiveProcesses;
            public UIntPtr Affinity;
            public uint PriorityClass, SchedulingClass;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(SafeFileHandle job, int type, ref Limits info, int bytes);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool IsProcessInJob(IntPtr process, SafeFileHandle job, out bool member);

        private readonly SafeFileHandle job;
        private readonly long original, background;
        private bool limited;

        public MirrorCpuBudget(Process editor, long performance)
        {
            original = editor.ProcessorAffinity.ToInt64();
            background = original & ~performance;
            if (IntPtr.Size != 8 || performance == 0 || (original & performance) != performance ||
                Count(background) < 4 || Count(performance) < 6) return;

            job = CreateJobObject(IntPtr.Zero, null);
            if (job.IsInvalid || !AssignProcessToJobObject(job, editor.Handle))
            {
                var error = new Win32Exception();
                job.Dispose();
                throw error;
            }
        }

        private static int Count(long mask)
        {
            int bits = 0;
            for (; mask != 0; mask &= mask - 1) ++bits;
            return bits;
        }

        public void CheckForPlayer()
        {
            if (job == null) return;
            bool playing = false;
            foreach (Process player in Process.GetProcessesByName("EmberdelveNet"))
            {
                using (player)
                {
                    // A network test may have launched its own player inside this job.
                    try
                    {
                        bool member;
                        if (!IsProcessInJob(player.Handle, job, out member) || !member) playing = true;
                    }
                    catch (InvalidOperationException) { } // player already exited
                    catch (Win32Exception) { playing = true; }
                }
            }
            Update(playing);
        }

        public void Update(bool playing)
        {
            if (job == null || playing == limited) return;
            const int basicLimits = 2;
            const uint affinity = 0x10;
            var limits = new Limits { Flags = affinity, Affinity = (UIntPtr)(ulong)(playing ? background : original) };
            if (!SetInformationJobObject(job, basicLimits, ref limits, Marshal.SizeOf(typeof(Limits))))
                throw new Win32Exception();
            limited = playing;
        }

        public void Dispose()
        {
            // No kill-on-close flag. Timeouts remain owned by the original runner.
            if (job != null) job.Dispose();
        }
    }
}
