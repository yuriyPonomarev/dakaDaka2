#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Emberdelve.Review
{
    // Records the actual backbuffer, including UI, of this opt-in local review client.
    // Each CSV row points to one JPEG inside the MJPEG stream. Timestamps retain dropped frames.
    [DisallowMultipleComponent]
    public sealed class PackagedRaidFrames : MonoBehaviour
    {
        private const double Interval = 1.0 / 15;
        private const double MaxSeconds = 240;
        private const long MaxBytes = 192L * 1024 * 1024;
        private FileStream _frames;
        private StreamWriter _index;
        private Texture2D _image;

        // The driver owns the output directory and the recorder lifetime.
        public static void Attach(GameObject owner, string claimedProfile) =>
            owner.AddComponent<PackagedRaidFrames>().Begin(claimedProfile);

        private void Begin(string claimedProfile)
        {
            try
            {
                _frames = new FileStream(Path.Combine(claimedProfile, "gameview.mjpg"), FileMode.CreateNew,
                    FileAccess.Write, FileShare.Read, 65536);
                _index = new StreamWriter(new FileStream(Path.Combine(claimedProfile, "gameview.csv"),
                    FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
                _index.WriteLine("frame,utc,seconds,offset,bytes,width,height");
                StartCoroutine(Record());
            }
            catch (Exception error) { StopRecording("open failed: " + error.Message); }
        }

        private IEnumerator Record()
        {
            var endOfFrame = new WaitForEndOfFrame();
            double first = -1;
            double due = 0;
            int count = 0;
            while (_frames != null)
            {
                yield return endOfFrame;
                double now = Time.realtimeSinceStartupAsDouble;
                if (now < due) continue;
                if (first < 0) first = now;
                if (now - first >= MaxSeconds || _frames.Length >= MaxBytes) break;
                try
                {
                    if (Screen.width <= 0 || Screen.height <= 0 || Screen.width > 1920 || Screen.height > 1080)
                        throw new IOException("unexpected review window size");
                    if (_image == null || _image.width != Screen.width || _image.height != Screen.height)
                    {
                        if (_image != null) Destroy(_image);
                        _image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                    }
                    DateTime utc = DateTime.UtcNow;
                    RenderTexture before = RenderTexture.active;
                    try
                    {
                        RenderTexture.active = null;
                        _image.ReadPixels(new Rect(0, 0, _image.width, _image.height), 0, 0, false);
                    }
                    finally { RenderTexture.active = before; }
                    byte[] jpeg = _image.EncodeToJPG(76);
                    if (jpeg == null || jpeg.Length < 4) throw new IOException("empty backbuffer capture");
                    long offset = _frames.Position;
                    _frames.Write(jpeg, 0, jpeg.Length);
                    _index.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0},{1:O},{2:F6},{3},{4},{5},{6}",
                        count, utc, now - first, offset, jpeg.Length, _image.width, _image.height));
                    if (++count % 15 == 1) { _frames.Flush(); _index.Flush(); }
                    due = now + Interval;
                }
                catch (Exception error) { StopRecording("capture failed: " + error.Message); }
            }
            StopRecording("capture ended after " + count + " frames");
        }

        private void StopRecording(string reason)
        {
            if (_frames == null && _index == null && _image == null) return;
            _frames?.Dispose();
            _frames = null;
            _index?.Dispose();
            _index = null;
            if (_image != null) Destroy(_image);
            _image = null;
            Debug.Log("[PackagedRaidFrames] " + reason);
        }

        private void OnDestroy() => StopRecording("review client closed");
    }
}
#endif
