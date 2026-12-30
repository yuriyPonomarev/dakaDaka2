#if (DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE) && !UNITY_EDITOR
using System;
using System.Threading;
using UnityEngine;

namespace Emberdelve.Review
{
    // Attach to the listener in the isolated window only. Exercise the real mixer,
    // verify that it produced a signal, and discard that signal before output.
    internal sealed class RaidMixProbe : MonoBehaviour
    {
        private int blocks, signal;
        public int Blocks => Volatile.Read(ref blocks);
        public int Signal => Volatile.Read(ref signal);

        private void OnAudioFilterRead(float[] data, int channels)
        {
            for (int i = 0; i < data.Length; ++i)
                if (Math.Abs(data[i]) > .00001f)
                {
                    Interlocked.Increment(ref signal);
                    break;
                }
            Array.Clear(data, 0, data.Length);
            Interlocked.Increment(ref blocks);
        }

        private void OnDisable() => AudioListener.volume = 0f;
    }
}
#endif
