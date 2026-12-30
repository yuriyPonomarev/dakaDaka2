#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;
using System.Runtime.InteropServices;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;

namespace Emberdelve.App
{
    // One foreground client, no machine-wide settings. Respect launchers that have
    // already chosen a worker count, CPU mask or a nonstandard priority.
    internal static class PlayerScheduling
    {
        internal static bool Select(byte[] records, int size, out ulong mask, out int workers)
        {
            mask = 0;
            workers = 0;
            if (records == null || size > records.Length || size < 20) return false;

            int slowest = 256, fastest = -1;
            ulong logical = 0, cores = 0;
            for (int i = 0; i < size;)
            {
                // SYSTEM_CPU_SET_INFORMATION has variable length. Only the stable
                // fields up to AllFlags are needed, all relative to processor group 0.
                if (size - i < 20) return false;
                int length = BitConverter.ToInt32(records, i);
                if (length < 20 || length > size - i || BitConverter.ToInt32(records, i + 4) != 0 ||
                    BitConverter.ToUInt16(records, i + 12) != 0 || (records[i + 19] & 2) != 0)
                    return false;
                int cpu = records[i + 14], core = records[i + 15], performance = records[i + 18];
                if (cpu >= 64 || core >= 64) return false;
                slowest = Math.Min(slowest, performance);
                if (performance > fastest)
                {
                    fastest = performance;
                    logical = cores = 0;
                }
                if (performance == fastest)
                {
                    logical |= 1UL << cpu;
                    cores |= 1UL << core;
                }
                i += length;
            }
            if (slowest == fastest) return false;
            int count = 0;
            for (; cores != 0; cores &= cores - 1) ++count;
            if (count < 6) return false;
            mask = logical;
            workers = count - 1; // reserve one physical core for the main thread
            return true;
        }

#if !UNITY_EDITOR
        [DllImport("kernel32.dll")]
        private static extern bool GetSystemCpuSetInformation([Out] byte[] records, int length, out int used, IntPtr process, uint flags);
        [DllImport("kernel32.dll")]
        private static extern bool GetProcessAffinityMask(IntPtr process, out ulong current, out ulong system);
        [DllImport("kernel32.dll")]
        private static extern bool SetProcessAffinityMask(IntPtr process, ulong mask);
        [DllImport("kernel32.dll")]
        private static extern uint GetPriorityClass(IntPtr process);
        [DllImport("kernel32.dll")]
        private static extern bool SetPriorityClass(IntPtr process, uint priority);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Configure()
        {
            var args = Environment.GetCommandLineArgs();
            bool Has(string flag) => Array.IndexOf(args, flag) >= 0;
            if (IntPtr.Size != 8 || Has("-ember-default-scheduling") || Has("-job-worker-count") ||
                Has("-nographics") || Has("-ember-ecs-server") || (Application.isBatchMode && !Has("-ember-sample-raid")))
                return;

            var self = new IntPtr(-1); // current process pseudo-handle
            const uint normal = 0x20, aboveNormal = 0x8000;
            try
            {
                if (!GetProcessAffinityMask(self, out ulong current, out ulong system) || current != system ||
                    GetPriorityClass(self) != normal) return;
                GetSystemCpuSetInformation(null, 0, out int bytes, self, 0);
                if (bytes <= 0 || bytes > 1024 * 1024) return;
                var data = new byte[bytes];
                if (!GetSystemCpuSetInformation(data, bytes, out int size, self, 0) ||
                    !Select(data, size, out ulong mask, out int workers) || (current & mask) != mask) return;

                int before = JobsUtility.JobWorkerCount;
                if (before < workers || !SetProcessAffinityMask(self, mask)) return;
                JobsUtility.JobWorkerCount = workers;
                bool raised = SetPriorityClass(self, aboveNormal);
                Debug.Log($"[PlayerScheduling] mask={mask} workers={before}->{JobsUtility.JobWorkerCount} aboveNormal={raised}");
            }
            catch (EntryPointNotFoundException) { } // Windows without CPU sets
        }
#endif
    }
}
#endif
