using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DakaDaka.CryptDemo.EditorTools
{
    /// <summary>
    /// Review of the low-poly fire and dust particles: opens a crypt demo scene as an isolated preview scene (the user's
    /// open scenes are untouched), builds <see cref="CryptFireParticles"/>, and writes 30 Hz contact sheets of a torch,
    /// a brazier, a cold brazier, a candle and a dust view. The shader lamp globals are restored afterwards.
    /// </summary>
    public static class CryptFireReview
    {
        const int W = 480, H = 360, Frames = 12, PerRow = 6;

        public static string Render(string scenePath, string outDir)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Not in Play mode");
            Directory.CreateDirectory(outDir);
            var log = new StringBuilder();
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false; // otherwise new particle variants are skipped in camera.Render
            var scene = EditorSceneManager.OpenPreviewScene(scenePath);
            var cameraObject = new GameObject("CryptFireReviewCamera");
            try
            {
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraObject, scene);
                var camera = cameraObject.AddComponent<Camera>();
                camera.scene = scene;
                camera.fieldOfView = 68; camera.nearClipPlane = .03f; camera.farClipPlane = 200;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.02f, .025f, .035f);
                cameraObject.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;

                var lamps = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<CryptDemoLamps>(true)).First();
                var picker = lamps.GetComponent<CryptMiniMapLamps>();
                var fire = lamps.gameObject.AddComponent<CryptFireParticles>();
                fire.Build();
                log.AppendLine("flames " + fire.flames.Count + ": " + string.Join(", ", fire.flames.GroupBy(f => f.kind + (f.cold ? " cold" : "")).Select(g => g.Key + " " + g.Count())));
                var systems = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ParticleSystem>(true)).ToArray();
                for (int i = 0; i < systems.Length; i++) { systems[i].useAutoRandomSeed = false; systems[i].randomSeed = (uint)(500 + i); }
                var physics = scene.GetPhysicsScene();

                var picks = new List<(string label, CryptFireParticles.Flame flame)>();
                void Pick(string label, Func<CryptFireParticles.Flame, bool> match)
                {
                    var found = fire.flames.Where(match).ToList();
                    if (found.Count > 0) picks.Add((label, found[found.Count / 2]));
                    else log.AppendLine(label + ": none in this scene");
                }
                Pick("torch", f => f.kind == CryptFireParticles.FireKind.Torch && !f.cold);
                Pick("brazier", f => f.kind == CryptFireParticles.FireKind.Brazier && !f.cold);
                Pick("brazier_cold", f => f.kind == CryptFireParticles.FireKind.Brazier && f.cold);

                foreach (var (label, flame) in picks)
                {
                    Vector3 b = flame.owner.TransformPoint(flame.localBase);
                    float distance = label == "candle" ? .55f : label == "torch" ? 1.3f : 2.2f;
                    Vector3 eye = Vector3.zero; bool ok = false;
                    for (int a = 0; a < 16 && !ok; a++)
                    {
                        Vector3 dir = Quaternion.Euler(0, a * 22.5f, 0) * Vector3.forward;
                        Vector3 from = b + Vector3.up * flame.height * .5f;
                        eye = from + dir * distance + Vector3.up * (label == "candle" ? .12f : .3f);
                        Vector3 start = from + dir * .15f;
                        ok = !physics.Raycast(start, eye - start, out _, (eye - start).magnitude) && !physics.Raycast(eye, dir, out _, .4f);
                    }
                    if (picker != null) picker.Select(eye);
                    lamps.Apply();
                    camera.transform.position = eye;
                    camera.transform.LookAt(b + Vector3.up * flame.height * (label == "candle" ? .6f : .55f));
                    Sheet(camera, systems, fire.dust, Path.Combine(outDir, label + ".png"));
                    log.AppendLine(label + " base " + b.ToString("F2") + " h " + flame.height.ToString("F2") + " r " + flame.radius.ToString("F2") + " eye " + eye.ToString("F2") + " clear " + ok);
                }

                // Dust: in the warm pool of the brazier, looking across it into the dark.
                var pool = picks.FirstOrDefault(p => p.label == "brazier");
                if (pool.label != null)
                {
                    Vector3 b = pool.flame.owner.TransformPoint(pool.flame.localBase);
                    var view = camera.transform.position;
                    camera.transform.position = b + (view - b).normalized * 1.3f + Vector3.up * .5f;
                    camera.transform.LookAt(camera.transform.position + Vector3.Cross(Vector3.up, (view - b).normalized) * 3f);
                    if (picker != null) picker.Select(camera.transform.position);
                    lamps.Apply();
                    Sheet(camera, systems, fire.dust, Path.Combine(outDir, "dust.png"));
                }
                File.WriteAllText(Path.Combine(outDir, "views.txt"), log.ToString());
                return log.ToString();
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
                EditorSceneManager.ClosePreviewScene(scene);
                ShaderUtil.allowAsyncCompilation = async;
                foreach (var lamps in Object.FindObjectsByType<CryptDemoLamps>(FindObjectsSortMode.None)) lamps.Apply();
            }
        }

        static void Sheet(Camera camera, ParticleSystem[] systems, ParticleSystem dust, string file)
        {
            if (dust != null) dust.transform.position = camera.transform.position;
            var sheet = new Texture2D(W * PerRow, H * (Frames / PerRow), TextureFormat.RGB24, false);
            var target = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var frame = new Texture2D(W, H, TextureFormat.RGB24, false);
            for (int i = 0; i < Frames; i++)
            {
                float time = 6f + i / 30f;
                Shader.SetGlobalVector("_Time", new Vector4(time / 20, time, time * 2, time * 3));
                foreach (var ps in systems) if (ps.transform.parent == null || ps.transform.parent.GetComponentInParent<ParticleSystem>() == null) ps.Simulate(time, true, true, true);
                camera.targetTexture = target; camera.Render();
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, W, H), 0, 0); frame.Apply();
                sheet.SetPixels(i % PerRow * W, (Frames / PerRow - 1 - i / PerRow) * H, W, H, frame.GetPixels());
            }
            RenderTexture.active = null; camera.targetTexture = null;
            sheet.Apply();
            File.WriteAllBytes(file, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet); Object.DestroyImmediate(frame); Object.DestroyImmediate(target);
        }
    }
}
