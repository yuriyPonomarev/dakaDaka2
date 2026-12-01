// Edit Mode review of the imported Ember Keeper: the Animator, the brazier light, the throw
// preview and the projectile are stepped by hand at 60 Hz in an isolated preview scene and
// every second step is rendered, so the frames show what the prefabs do without Play Mode.
// Run in the primary DakaDaka Editor after import_unity.csx. Frames go to
// Logs/acceptance/ember-keeper-unity/frames (30 per second); join them with
//   blender -b --factory-startup --python Tools/Art/EmberKeeper/encode_video.py -- Logs/acceptance/ember-keeper-unity/frames Logs/acceptance/ember-keeper-unity/EmberKeeper-Unity.mp4
var project = System.IO.Path.GetDirectoryName(Application.dataPath).Replace('\\', '/');
if (!project.Equals("C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff", System.StringComparison.OrdinalIgnoreCase)
    || EditorApplication.isPlayingOrWillChangePlaymode)
    throw new System.InvalidOperationException("Select the primary DakaDaka Editor in Edit Mode.");

const string folder = "Assets/Emberdelve/Art/Models/Original/EmberKeeper";
var proofDir = System.IO.Path.Combine(project, "Logs/acceptance/ember-keeper-unity");
var frameDir = System.IO.Path.Combine(proofDir, "frames");
if (System.IO.Directory.Exists(frameDir)) System.IO.Directory.Delete(frameDir, true);
System.IO.Directory.CreateDirectory(frameDir);
var before = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
var wasDirty = before.isDirty;
int rootsBefore = before.rootCount;
var report = new System.Text.StringBuilder();
var shader = Shader.Find("Universal Render Pipeline/Lit");
var temporary = new System.Collections.Generic.List<UnityEngine.Object>();
var preview = new PreviewRenderUtility();
try
{
    System.Func<Color, Material> paint = colour =>
    {
        var m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        m.SetColor("_BaseColor", colour.gamma);
        m.SetFloat("_Smoothness", .08f);
        temporary.Add(m);
        return m;
    };
    var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
    floor.name = "Review floor";
    floor.transform.localScale = new Vector3(240f, .2f, 240f);
    floor.transform.position = new Vector3(0f, -.1f, 0f);
    floor.GetComponent<Renderer>().sharedMaterial = paint(new Color(.115f, .086f, .066f));
    preview.AddSingleGO(floor);
    var standIn = GameObject.CreatePrimitive(PrimitiveType.Capsule);
    standIn.name = "Review player stand-in";
    standIn.transform.localScale = new Vector3(.45f, .9f, .45f);             // 1.8 m tall
    standIn.GetComponent<Renderer>().sharedMaterial = paint(new Color(.20f, .22f, .26f));
    preview.AddSingleGO(standIn);
    standIn.SetActive(false);

    var keeper = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/EmberKeeper_ThrowPreview.prefab"));
    preview.AddSingleGO(keeper);
    keeper.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
    var animator = keeper.GetComponent<Animator>();
    var fire = keeper.GetComponent<Emberdelve.Art.EmberKeeperFire>();
    var thrower = keeper.GetComponent<Emberdelve.Art.EmberKeeperThrowPreview>();
    thrower.pauseSeconds = 2.4f;
    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
    animator.Rebind();
    animator.Update(0f);

    var camera = preview.camera;
    camera.clearFlags = CameraClearFlags.SolidColor;
    camera.backgroundColor = new Color(.030f, .024f, .020f, 1f);
    camera.orthographic = true;
    camera.nearClipPlane = .05f;
    camera.farClipPlane = 200f;
    preview.lights[0].intensity = .85f;
    preview.lights[0].color = new Color(1f, .86f, .70f);
    preview.lights[0].transform.rotation = Quaternion.Euler(38f, 120f, 0f);
    preview.lights[1].intensity = .35f;
    preview.lights[1].color = new Color(.62f, .74f, 1f);
    preview.lights[1].transform.rotation = Quaternion.Euler(20f, 300f, 0f);
    preview.ambientColor = new Color(.075f, .068f, .064f);
    // Seen from the side of the free hand, as in the Blender review: close for stance, walk and death, wide for the throws.
    System.Action<bool> frame = wide =>
    {
        Vector3 centre = keeper.transform.position + (wide ? new Vector3(0f, 1.45f, 4.4f) : new Vector3(0f, 1.0f, .25f));
        camera.orthographicSize = wide ? 3.3f : 1.45f;
        camera.transform.position = centre + new Vector3(-1f, .16f, .50f).normalized * 30f;
        camera.transform.LookAt(centre);
    };

    // Between hand-made renders in Edit Mode Unity does not re-skin a mesh whose bones moved; in Play Mode the player loop does.
    System.Action<GameObject> reskin = root =>
    {
        foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.forceMatrixRecalculationPerRender = true;
    };
    reskin(keeper);
    var shots = new System.Collections.Generic.List<Emberdelve.Art.EmberKeeperFireball>();
    var announced = new System.Collections.Generic.HashSet<Emberdelve.Art.EmberKeeperFireball>();
    float clock = 0f, walked = 0f, lightLow = 99f, lightHigh = 0f;
    int rendered = 0, steps = 0;
    bool throwing = false, walking = false;
    System.Action<float> step = dt =>
    {
        clock += dt;
        if (walking && animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Walk") && !animator.IsInTransition(0))
        {
            keeper.transform.position += keeper.transform.forward * (.26f * dt);
            walked += .26f * dt;
        }
        animator.Update(dt);
        if (throwing)
        {
            var known = thrower.Last;
            thrower.Step(dt);
            if (thrower.Last != null && thrower.Last != known)
            {
                var shot = thrower.Last;
                reskin(shot.gameObject);
                shot.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                shot.animator.Rebind();
                shot.animator.Update(0f);
                shots.Add(shot);
                report.AppendLine("  throw " + shots.Count + " (" + thrower.LastTrigger + "): released " + thrower.ReleaseSeconds.ToString("0.000") + " s into the attack at "
                    + (thrower.ReleasePoint - keeper.transform.position).ToString("0.000") + " from the feet, " + thrower.ReleaseVelocity.magnitude.ToString("0.00")
                    + " m/s, " + (Mathf.Asin(thrower.ReleaseVelocity.normalized.y) * Mathf.Rad2Deg).ToString("0.0") + " deg, scene " + shot.gameObject.scene.name);
            }
        }
        fire.Apply();
        if (animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Death") == false)
        {
            lightLow = Mathf.Min(lightLow, fire.brazierLight.intensity);
            lightHigh = Mathf.Max(lightHigh, fire.brazierLight.intensity);
        }
        foreach (var shot in shots)
        {
            if (shot.Finished) continue;
            shot.animator.Update(dt);
            shot.Step(dt);
            shot.ApplyGlow();
            if (shot.Bursting && announced.Add(shot))
                report.AppendLine("    met " + (shot.ContactCollider ? shot.ContactCollider.name : "nothing") + (shot.ContactOnGround ? " (floor burst)" : " (body burst, no floor fire)") + " after " + shot.FlightSeconds.ToString("0.00") + " s at "
                    + (shot.ContactPoint - keeper.transform.position).ToString("0.00") + " from the feet");
        }
    };
    System.Action<float, bool> play = (seconds, wide) =>
    {
        int count = Mathf.RoundToInt(seconds * 60f);
        for (int i = 0; i < count; i++)
        {
            step(1f / 60f);
            if (steps++ % 2 != 0) continue;
            frame(wide);
            preview.BeginStaticPreview(new Rect(0, 0, 1280, 720));
            preview.Render(true);
            var picture = preview.EndStaticPreview();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(frameDir, rendered.ToString("00000") + ".png"), picture.EncodeToPNG());
            if (rendered == 0) report.AppendLine("  frame size " + picture.width + "x" + picture.height);
            UnityEngine.Object.DestroyImmediate(picture);
            rendered++;
        }
    };
    System.Action<string> mark = label => report.AppendLine("  " + label + " from frame " + rendered + " (" + clock.ToString("0.00") + " s)");

    mark("Idle");
    play(2.0f, false);
    mark("Walk");
    walking = true;
    animator.SetFloat("Speed", .26f);
    play(3.3f, false);
    animator.SetFloat("Speed", 0f);
    walking = false;
    play(.5f, false);
    // The two throws in turn, first at the floor, then at a stand-in: overhand, underhand, overhand, underhand.
    mark("Both attacks at the floor");
    throwing = true;
    play(13.45f, true);
    standIn.transform.position = keeper.transform.position + keeper.transform.forward * 6.0f + Vector3.up * .9f;
    standIn.SetActive(true);
    thrower.target = standIn.transform;
    thrower.aimHeight = .55f;                                                  // the stand-in's pivot is its middle: aim at the chest
    mark("Both attacks at the stand-in");
    play(11.15f, true);
    throwing = false;
    standIn.SetActive(false);
    mark("Death");
    animator.SetTrigger("Die");
    play(3.4f, false);
    report.AppendLine("  walked " + walked.ToString("0.00") + " m; brazier light before the death " + lightLow.ToString("0.00") + ".." + lightHigh.ToString("0.00")
        + ", after it " + (fire.brazierLight.enabled ? fire.brazierLight.intensity.ToString("0.00") : "off") + "; " + rendered + " frames");
    // The burst alone, close: every second step of the Explode clip on the floor.
    var closeDir = System.IO.Path.Combine(proofDir, "burst-closeup");
    if (System.IO.Directory.Exists(closeDir)) System.IO.Directory.Delete(closeDir, true);
    System.IO.Directory.CreateDirectory(closeDir);
    keeper.SetActive(false);
    var lone = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/EmberKeeperFireball.prefab"));
    preview.AddSingleGO(lone);
    reskin(lone);
    var loneShot = lone.GetComponent<Emberdelve.Art.EmberKeeperFireball>();
    lone.transform.position = new Vector3(0f, 1.2f, 0f);
    loneShot.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
    loneShot.animator.Rebind();
    loneShot.animator.Update(0f);
    loneShot.Launch(Vector3.down * 6f, null);
    camera.orthographicSize = 2.6f;
    camera.transform.position = new Vector3(0f, 1.3f, 0f) + new Vector3(-1f, .35f, .50f).normalized * 20f;
    camera.transform.LookAt(new Vector3(0f, 1.3f, 0f));
    int close = 0;
    for (int i = 0; i < 140 && !loneShot.Finished; i++)
    {
        loneShot.animator.Update(1f / 60f);
        loneShot.Step(1f / 60f);
        loneShot.ApplyGlow();
        if (i % 2 != 0) continue;
        preview.BeginStaticPreview(new Rect(0, 0, 960, 720));
        preview.Render(true);
        var picture = preview.EndStaticPreview();
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(closeDir, close.ToString("00") + ".png"), picture.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(picture);
        var state = loneShot.animator.GetCurrentAnimatorStateInfo(0);
        report.AppendLine("    close " + close.ToString("00") + (loneShot.Bursting ? " burst" : " flight") + " state " + (state.IsName("Base Layer.Explode") ? "Explode " + (state.normalizedTime * state.length).ToString("0.000") : "Flight")
            + " light " + (loneShot.glow.enabled ? loneShot.glow.intensity.ToString("0.0") : "off"));
        close++;
    }
    if (shots.Count != 4 || shots.Any(s => !s.Finished || s.ContactCollider == null))
        report.AppendLine("  WARNING: expected four throws that all met a collider.");
}
finally
{
    preview.Cleanup();
    foreach (var item in temporary) UnityEngine.Object.DestroyImmediate(item);
}
if (UnityEngine.SceneManagement.SceneManager.GetActiveScene() != before || before.isDirty != wasDirty || before.rootCount != rootsBefore)
    report.AppendLine("  WARNING: the open scene changed (dirty " + wasDirty + " -> " + before.isDirty + ", roots " + rootsBefore + " -> " + before.rootCount + ").");
var result = "Unity " + Application.unityVersion + ", Edit Mode review\n" + report;
System.IO.File.WriteAllText(System.IO.Path.Combine(proofDir, "unity-review.txt"), result);
return result;
