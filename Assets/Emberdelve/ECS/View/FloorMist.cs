using Emberdelve.Components;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Emberdelve.View
{
    /// <summary>
    /// Mist lying on the crypt floors: low and dense in the middle of a room, taller and thinner along the walls, creeping up around
    /// props. It covers the main floor and the pits, a little higher there, runs down the stairs into them in a thin layer and rolls
    /// about half a metre down over open edges. Galleries and the stairs up to them stay bare. It is the only fog of the raid floors.
    /// <see cref="MistGround"/> knows where it lies, <see cref="MistProps"/> what stands in it, <see cref="MistLamps"/> what lights it
    /// and <see cref="FloorMistPass"/> draws it.
    /// </summary>
    public sealed class FloorMist : MonoBehaviour
    {
        /// <summary>Typical height of the layer in metres. It is lower in the middle of a room and higher along the walls.</summary>
        private const float Height = .33f;
        /// <summary>0 is an even layer. 1 tears it into drifting banks with tongues and gaps, without a straight top edge.</summary>
        private const float Ragged = 1f;
        /// <summary>Share of the light behind the mist that it picks up, so it glows near lamps and stays dark in corners.</summary>
        private const float Pickup = .45f;

        /// <summary>Neutral grey with a trace of warmth. A cooler grey reads as blue next to the torches.</summary>
        private Color tint;
        /// <summary>Density per metre at the floor.</summary>
        private float density;
        /// <summary>How many times denser it is on the tiers below the main floor.</summary>
        private float deep;

        private Camera eye;
        private MistGround ground;
        private MistProps props;
        private MistLamps lamps;
        private FloorMistPass pass;

        /// <summary>Share of the density the player keeps in the J panel. At 0 nothing is drawn.</summary>
        public float Amount { get; set; } = 1f;

#if DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
        /// <summary>Fixed time for recordings that are slower than real time. Null in the game.</summary>
        internal float? ReviewClock;
        internal MistGround ReviewGround => ground;
        internal MistProps ReviewProps => props;
        internal MistLamps ReviewLamps => lamps;
        internal FloorMistPass ReviewPass => pass;
        private float Now => ReviewClock ?? Time.time;
#else
        private static float Now => Time.time;
#endif

        /// <summary>Reads the floors and walls of a new level from the collision of its rooms. Runs once per level.</summary>
        /// <param name="bright">A level with more light. The same mist would disappear against its stone.</param>
        internal void Lay(Camera camera, NavGrid grid, NativeArray<MistGround.Room> rooms, bool bright)
        {
            Release();
            tint = bright ? new Color(.42f, .41f, .39f) : new Color(.29f, .282f, .268f);
            density = bright ? 1.35f : .5f;
            deep = bright ? 3f : 1f;
            eye = camera;
            ground = new MistGround(grid, rooms);
            props = new MistProps(ground);
            lamps = new MistLamps(ground);
            pass = new FloorMistPass();
        }

        /// <summary>Marks the props of a room, or one prop, so that the mist creeps up around them.</summary>
        internal void Wrap(Transform source, Matrix4x4 toWorld) => props?.Wrap(source, toWorld);
        internal void Wrap(Bounds prop) => props?.Mark(prop.min, prop.max);
        /// <summary>The prop that stood here is gone.</summary>
        internal void Unwrap(Vector3 middle) => props?.Remove(middle);
        /// <summary>Lets the lamps of a room, or one lamp, light the mist.</summary>
        internal void AddLamps(Transform source) => lamps?.Add(source);
        /// <summary>A lamp was put out or lit again.</summary>
        internal void SetLit(Transform lamp, bool lit) => lamps?.SetLit(lamp, lit);

        private void OnEnable() => RenderPipelineManager.beginCameraRendering += Enqueue;
        private void OnDisable() => RenderPipelineManager.beginCameraRendering -= Enqueue;
        private void OnDestroy() => Release();

        private void Release()
        {
            // The lamps may still be reading the ground.
            lamps?.Release();
            props?.Release();
            ground?.Release();
            pass?.Release();
            lamps = null;
            props = null;
            ground = null;
            pass = null;
        }

        private void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            // The inventory portrait and other helper cameras stay clear.
            if (pass == null || camera != eye || Amount <= 0) return;
            var colour = tint.linear;
            colour.a = Pickup;
            if (!pass.Prepare(ground, props.Map, lamps.Bake(), lamps.Heat, colour, new Vector4(density * Amount, Height, Ragged, deep), Now)) return;
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }
    }
}
