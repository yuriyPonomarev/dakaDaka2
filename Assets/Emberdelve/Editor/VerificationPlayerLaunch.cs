#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;

namespace Emberdelve.EditorTools
{
    internal static class VerificationPlayerLaunch
    {
        private const string EnableAudioOption = "-ember-proof-enable-audio";

        internal static ProcessStartInfo CreateStartInfo(string exe, string logPath, string gameArgs)
        {
            bool enableAudio = Array.Exists(Environment.GetCommandLineArgs(),
                arg => string.Equals(arg, EnableAudioOption, StringComparison.OrdinalIgnoreCase));
            // Unity 6000.2.5f1's native AudioManager selects FMOD's no-output driver for this switch.
            string audioArgument = enableAudio ? "" : " -disableaudio";
            return new ProcessStartInfo
            {
                FileName = exe,
                Arguments = ("-batchmode -nographics" + audioArgument + " -logFile \"" + logPath + "\" " + gameArgs).TrimEnd(),
                WorkingDirectory = Path.GetDirectoryName(exe),
                UseShellExecute = false,
                CreateNoWindow = true
            };
        }
    }
}
#endif
