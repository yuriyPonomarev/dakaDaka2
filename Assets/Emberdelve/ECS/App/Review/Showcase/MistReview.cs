#if (DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE) && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Emberdelve.Components;
using Emberdelve.View;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace Emberdelve.Review
{
    /// <summary>
    /// Shows and checks the floor mist in a hidden player. Options and how to start it: README.md in this folder.
    /// On every floor the camera flies low and slowly, with the mist and again without it. One picture per frame keeps flames in real
    /// time. It measures the cost, works the mist switch of the J panel, puts a lamp out and lights it again and breaks a barrel.
    /// Instead it can fly once through all rooms of floor 1 (<see cref="MistTour"/>) or take stills there.
    /// </summary>
    internal sealed class MistReview
    {
        internal enum Progress { Working, FloorDone, AllDone }

        private readonly RaidPlayerSample stage;
        private readonly bool tour, alive, parts;
        private readonly List<(int Floor, int From, int To)> flights = new();
        private readonly List<(Vector3 Eye, Quaternion Turn)> stills = new();
        private FloorMist mist;
        /// <summary>The picture of the flight, tour or stills that comes next. Below 0: not started.</summary>
        private int picture = -1;

        /// <summary>Seconds this review needs on top of the usual ones.</summary>
        internal double ExtraTime => tour ? 1100 : 540;

        /// <summary>Null if the player was not asked for it.</summary>
        internal static MistReview Create(RaidPlayerSample stage, string[] args) =>
            args.Contains("-ember-sample-mist") ? new MistReview(stage,args) : null;

        private MistReview(RaidPlayerSample stage, string[] args)
        {
            this.stage = stage;
            tour = args.Contains("-ember-sample-mist-tour");
            alive = args.Contains("-ember-sample-mist-alive");
            parts = args.Contains("-ember-sample-mist-parts");
            string[] List(string option)
            {
                int at = Array.IndexOf(args,option);
                return at >= 0 && at+1 < args.Length ? args[at+1].Split(',',StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
            }
            foreach (var flight in List("-ember-sample-mist-fly"))
            {
                var part = flight.Split(':','-');
                flights.Add((int.Parse(part[0]),int.Parse(part[1]),int.Parse(part[2])));
            }
            foreach (var still in List("-ember-sample-mist-shots"))
            {
                var n = still.Split(':').Select(text => float.Parse(text,CultureInfo.InvariantCulture)).ToArray();
                stills.Add((new Vector3(n[0],n[1],n[2]),Quaternion.Euler(n[4],n[3],0)));
            }
        }

        /// <summary>Which of the three checks of a floor is under way.</summary>
        private int task;

        /// <summary>Called every frame while the hero stands on a floor.</summary>
        internal Progress Run(double now, EntityManager server, int floor)
        {
            if (!mist && !(mist = UnityEngine.Object.FindFirstObjectByType<FloorMist>())) throw new InvalidOperationException("No floor mist on this floor");
            if (stills.Count > 0) return TakeStills(now,server) ? Progress.AllDone : Progress.Working;
            if (tour) return FlyTour(now,server) ? Progress.AllDone : Progress.Working;
            // The switch ends on the other choice on floors 1 and 2, so the mist is there for the rest in this order.
            bool done = (floor == 1 ? task : (task+2)%3) switch
            {
                0 => CheckProps(now,server,floor),
                1 => Fly(now,server,floor),
                _ => SwitchMist(now,server,floor)
            };
            if (!done) return Progress.Working;
            if (floor == 1 && task == 1 && flights.Count > 0 && flights.All(f => f.Floor == 1)) return Progress.AllDone;
            if (++task < 3) return Progress.Working;
            task = 0;
            return Progress.FloorDone;
        }

        // ---------------------------------------------------------------- the hero

        private double heroAt;

        // Nobody near the hero survives this, unless the review wants the monsters alive.
        private void PlaceHero(EntityManager server, float3 point, double now, float clear)
        {
            using var nearby = server.CreateEntityQuery(new EntityQueryDesc {
                All = new [] { ComponentType.ReadOnly<DamageEvent>() },
                Any = new [] { ComponentType.ReadOnly<EnemyBrain>(), ComponentType.ReadOnly<BotTag>() }
            });
            using var threats = nearby.ToEntityArray(Allocator.Temp);
            var tick = RaidPlayerSample.ReadOne<NetworkTime>(server).ServerTick;
            foreach (var enemy in threats)
            {
                var at = server.GetComponentData<LocalTransform>(enemy).Position;
                if (math.distance(at,point) <= clear)
                    server.GetBuffer<DamageEvent>(enemy).Add(new DamageEvent { Tick = tick, Point = at+math.up(), Amount = 10000 });
            }
            var hero = Hero(server);
            var pose = server.GetComponentData<LocalTransform>(hero);
            pose.Position = point+new float3(0,.03f,0);
            server.SetComponentData(hero,pose);
            heroAt = now;
        }

        private static Entity Hero(EntityManager server) => RaidPlayerSample.ReadOne<Emberdelve.Components.ConnectionState>(server).Character;
        private static float3 HeroPlace(EntityManager server) => server.GetComponentData<LocalTransform>(Hero(server)).Position;

        private static void KeepAlive(EntityManager server)
        {
            var health = server.GetComponentData<Health>(Hero(server));
            health.Value = health.Max;
            server.SetComponentData(Hero(server),health);
        }

        // Without it the closing zone would reach a long recording.
        private static void FreshClock(EntityManager server)
        {
            using var timer = server.CreateEntityQuery(ComponentType.ReadWrite<RaidClock>());
            var clock = timer.GetSingleton<RaidClock>();
            clock.Started = RaidPlayerSample.ReadOne<NetworkTime>(server).ServerTick;
            timer.SetSingleton(clock);
        }

        // ---------------------------------------------------------------- pictures

        /// <summary>The view from a flying camera, without the hero and the HUD.</summary>
        /// <param name="last">The game hides bodies and lamps outside its camera. It has to see the flight, so the camera stays there until
        /// the last picture.</param>
        private void TakePicture(Vector3 eye, Quaternion turn, string name, float clock, bool withMist, bool measure, bool last)
        {
            var view = stage.View.transform;
            var (wasEye,wasTurn) = (view.position,view.rotation);
            var active = RenderTexture.active;
            var body = stage.Actor.GetComponentsInChildren<Renderer>().Where(r => !r.forceRenderingOff).ToArray();
            var hud = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.enabled).ToArray();
            try
            {
                foreach (var part in body) part.forceRenderingOff = true;
                foreach (var canvas in hud) canvas.enabled = false;
                mist.ReviewClock = clock;
                view.SetPositionAndRotation(eye,turn);
                if (measure) MeasureCost(name);
                mist.enabled = withMist;
                stage.View.Render();
                stage.SavePicture(stage.Target,Path.Combine(stage.Folder,name+".jpg"));
            }
            finally
            {
                foreach (var part in body) if (part) part.forceRenderingOff = false;
                foreach (var canvas in hud) if (canvas) canvas.enabled = true;
                RenderTexture.active = active;
                mist.enabled = true;
                mist.ReviewClock = null;
                if (last) view.SetPositionAndRotation(wasEye,wasTurn);
            }
        }

        // Whole 1080p frames with and without the mist, each finished on the GPU before the next one starts. The middle one of
        // all pairs counts: a mean follows the few frames the system was busy with something else.
        private void MeasureCost(string name)
        {
            const int pairs = 121;
            var pixel = new Texture2D(1,1,TextureFormat.RGB24,false);
            var cost = new double[2];
            var plain = new List<double>();
            var extra = new List<double>();
            for (int round = 0; round <= pairs; ++round)
            {
                for (int k = 0; k < 2; ++k)
                {
                    int i = (k+round)&1;
                    mist.enabled = i > 0;
                    double before = Time.realtimeSinceStartupAsDouble;
                    stage.View.Render();
                    RenderTexture.active = stage.Target;
                    pixel.ReadPixels(new Rect(0,0,1,1),0,0,false);
                    cost[i] = Time.realtimeSinceStartupAsDouble-before;
                }
                if (round == 0) continue; // the first pair prepares shaders and textures
                plain.Add(cost[0]);
                extra.Add(cost[1]-cost[0]);
            }
            plain.Sort();
            extra.Sort();
            UnityEngine.Object.Destroy(pixel);
            Debug.Log(FormattableString.Invariant($"[RaidSample] mist cost {name}: without={plain[pairs/2]*1000:F2}ms mist=+{extra[pairs/2]*1000:F2}ms"));
        }

        // ---------------------------------------------------------------- flights

        private List<WalkPath.Step> flight = new();
        private int leg;
        private bool without;

        // True once every flight of this floor is recorded.
        private bool Fly(double now, EntityManager server, int floor)
        {
            var legs = flights.Where(f => f.Floor == floor).ToList();
            var grid = RaidPlayerSample.ReadOne<NavGrid>(server);
            if (flights.Count == 0) legs.Add((floor,grid.Index(HeroPlace(server)),0));
            if (leg >= legs.Count) { leg = 0; return true; }
            KeepAlive(server);
            float clear = alive ? 0 : 40;
            if (picture < 0)
            {
                FreshClock(server);
                // The second pass repeats the way of the first.
                if (!without) flight = WalkPath.Plan(grid,legs[leg].From,legs[leg].To);
                if (flight.Count == 0) { ++leg; return false; }
                // The whole way is cleared before the first picture. Nobody may fall in front of the camera.
                if (!alive) for (int k = 0; k < flight.Count-WalkPath.Hold; k += 60) PlaceHero(server,grid.Center(flight[k].Cell),now,clear);
                PlaceHero(server,grid.Center(flight[0].Cell),now,clear);
                picture = 0;
                return false;
            }
            if (picture == 0 && now-heroAt < (without ? 1.5 : 6)) return false;
            var step = flight[picture];
            // The hidden hero follows a few steps behind, so rooms and monsters react as in play.
            if (picture > 0 && picture%45 == 0 && picture < flight.Count-WalkPath.Hold) PlaceHero(server,grid.Center(step.Cell),now,clear);
            TakePicture(step.Eye,step.Turn,$"fly{floor}{(char)('a'+leg)}-{(without ? "off" : "on")}-{picture:D4}",400+leg*50+picture/60f,
                !without,picture == 0 && !without,picture == flight.Count-1);
            if (++picture < flight.Count) return false;
            picture = -1;
            if (without) ++leg;
            without = !without;
            return false;
        }

        private readonly List<(Vector3 Eye, Quaternion Turn, Vector3 Foot)> tourPath = new();

        private bool FlyTour(double now, EntityManager server)
        {
            KeepAlive(server);
            if (picture < 0)
            {
                Debug.Log("[RaidSample] mist tour "+MistTour.Plan(mist.ReviewGround,HeroPlace(server),tourPath));
                PlaceHero(server,tourPath[0].Foot,now,500);
                FreshClock(server);
                picture = 0;
                return false;
            }
            if (picture == 0 && now-heroAt < 8) return false;
            if (picture%600 == 599) FreshClock(server);
            if (picture > 0 && picture%30 == 0) PlaceHero(server,tourPath[picture].Foot,now,0);
            TakePicture(tourPath[picture].Eye,tourPath[picture].Turn,$"tour-{picture:D5}",400+picture/60f,true,false,picture == tourPath.Count-1);
            return ++picture >= tourPath.Count;
        }

        // Every still with and without the mist, and the cost there. With -ember-sample-mist-parts also every part of the mist alone.
        private bool TakeStills(double now, EntityManager server)
        {
            const int rest = 40; // the lamps of a view need a few frames
            if (picture < 0)
            {
                MistTour.Dump(mist.ReviewGround,Path.Combine(stage.Folder,"ground.bin"));
                // Where the rooms are, to choose places for stills.
                foreach (var room in mist.GetComponentsInChildren<Transform>().Where(t => t.parent == mist.transform && t.Find("Architecture")))
                    Debug.Log(FormattableString.Invariant($"[RaidSample] room {room.name} {room.position.x:F0}:{room.position.y:F0}:{room.position.z:F0} turned {room.eulerAngles.y:F0}"));
            }
            int still = ++picture/rest, frame = picture%rest;
            if (still >= stills.Count) return true;
            var (eye,turn) = stills[still];
            if (frame == 0) PlaceHero(server,eye+Vector3.down*1.65f,now,60);
            stage.View.transform.SetPositionAndRotation(eye,turn);
            if (frame == rest-3 && parts)
            {
                foreach (var part in new[] { FloorMistPass.Stage.Body, FloorMistPass.Stage.Sheets, FloorMistPass.Stage.Stairs, FloorMistPass.Stage.Falls })
                {
                    mist.ReviewPass.ReviewPart = part;
                    TakePicture(eye,turn,$"part{still:D2}-{part}",400,true,false,false);
                }
                mist.ReviewPass.ReviewPart = null;
            }
            if (frame == rest-2) TakePicture(eye,turn,$"shot{still:D2}-on",400,true,true,false);
            if (frame == rest-1) TakePicture(eye,turn,$"shot{still:D2}-off",400,false,false,false);
            return false;
        }

        // ---------------------------------------------------------------- the J panel

        private int switchStep = -1, turns;
        private double switchAt;
        private bool wanted = true;
        private Color32[] before, first;
        private readonly List<string> live = new();
        private float leastChange, drift;

        // J, a click on the switch, J again. Floors 1 and 2 end on the other choice than they started with, and it has to survive the way down.
        private bool SwitchMist(double now, EntityManager server, int floor)
        {
            void Require(bool ok, string what) { if (!ok) throw new InvalidOperationException($"Mist switch, floor {floor}, turn {turns}: {what}"); }
            InputSystem.QueueStateEvent(stage.Keys,new KeyboardState());
            if (switchStep < 0)
            {
                MistTour.Dump(mist.ReviewGround,Path.Combine(stage.Folder,$"ground{floor}.bin"));
                Require(mist.Amount > 0 == wanted,"the choice did not come down from the floor above");
                Require(!RenderSettings.fog,"distance fog is still on");
                var grid = RaidPlayerSample.ReadOne<NavGrid>(server);
                var way = flights.FirstOrDefault(f => f.Floor == floor);
                var path = WalkPath.Plan(grid,way.From > 0 ? way.From : grid.Index(HeroPlace(server)),way.To);
                Require(path.Count > 0,"no way to look along");
                PlaceHero(server,grid.Center(path[0].Cell),now,alive ? 0 : 40);
                using var input = stage.Game.Clients[0].EntityManager.CreateEntityQuery(ComponentType.ReadWrite<SliceControl>());
                var controls = input.GetSingleton<SliceControl>();
                controls.Aim = new float2(WalkPath.LongestView(grid,path[0].Cell),14);
                input.SetSingleton(controls);
                turns = switchStep = 0;
                live.Clear();
                leastChange = float.MaxValue;
                drift = 0;
                switchAt = now+2;
                return false;
            }
            if (now < switchAt)
            {
                // A running record of the switch, apart from the compared pictures.
                if (now < switchAt-1.2) return false;
                stage.View.Render();
                stage.SavePicture(stage.Target,Path.Combine(stage.Folder,$"live{floor}-{live.Count:D4}.jpg"));
                live.Add(FormattableString.Invariant($"{live.Count},{now:F4}"));
                return false;
            }
            switchAt = now+1.2;
            var window = GameObject.Find("CisternControls/EffectsPanel");
            switch (switchStep++)
            {
                case 0:
                    before = SwitchPicture(floor,"game");
                    if (turns == 0) first = before;
                    InputSystem.QueueStateEvent(stage.Keys,new KeyboardState(Key.J));
                    return false;
                case 1:
                    Require(window,"J did not open the panel");
                    SwitchPicture(floor,"panel");
                    var toggle = window.transform.Find("FloorMist/Toggle").GetComponent<Toggle>();
                    Require(toggle.isOn == wanted,"the panel shows another state");
                    ExecuteEvents.Execute(toggle.gameObject,new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left },
                        ExecuteEvents.pointerClickHandler);
                    wanted = !wanted;
                    Require(mist.Amount > 0 == wanted,"the click did not reach the mist");
                    return false;
                case 2:
                    SwitchPicture(floor,"clicked");
                    InputSystem.QueueStateEvent(stage.Keys,new KeyboardState(Key.J));
                    return false;
            }
            Require(!window,"J did not close the panel");
            string prefix = "Emberdelve.SceneEffects.v1."+UnityEngine.Hash128.Compute(stage.Folder)+".";
            Require(PlayerPrefs.GetInt(prefix+"FloorMist.on",-1) == (wanted ? 1 : 0),"the choice was not saved");
            var after = SwitchPicture(floor,"after");
            float change = Difference(before,after);
            leastChange = Mathf.Min(leastChange,change);
            if (turns == 1) drift = Difference(first,after);
            Debug.Log(FormattableString.Invariant($"[RaidSample] mist switch floor={floor} turn={turns} on={wanted} change={change:F2}"));
            switchStep = 0;
            if (++turns < (floor == 3 ? 2 : 3)) return false;
            Debug.Log(FormattableString.Invariant($"[RaidSample] mist switch floor={floor} passed: least change={leastChange:F2}, same choice again={drift:F2}"));
            Require(leastChange > 2*drift && leastChange > .5f,"the picture did not follow the switch");
            File.WriteAllLines(Path.Combine(stage.Folder,$"live{floor}.csv"),live);
            switchStep = -1;
            return true;
        }

        // The mist holds still in the compared pictures, so only the switch can change it.
        private Color32[] SwitchPicture(int floor, string name)
        {
            mist.ReviewClock = 300;
            stage.View.Render();
            mist.ReviewClock = null;
            stage.SavePicture(stage.Target,Path.Combine(stage.Folder,$"switch{floor}-{turns}-{name}.jpg"));
            var prior = RenderTexture.active;
            var small = RenderTexture.GetTemporary(320,180,0);
            Graphics.Blit(stage.Target,small);
            RenderTexture.active = small;
            var copy = new Texture2D(320,180,TextureFormat.RGB24,false);
            copy.ReadPixels(new Rect(0,0,320,180),0,0,false);
            RenderTexture.active = prior;
            RenderTexture.ReleaseTemporary(small);
            var pixels = copy.GetPixels32();
            UnityEngine.Object.Destroy(copy);
            return pixels;
        }

        // Mean difference of a colour channel, 0 to 255.
        private static float Difference(Color32[] a, Color32[] b)
        {
            double sum = 0;
            for (int i = 0; i < a.Length; ++i) sum += Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b);
            return (float)(sum/a.Length/3);
        }

        // ---------------------------------------------------------------- lamps and barrels

        private int propStep = -1;
        private double propAt;
        private Entity lamp, barrel;
        private float3 lampPlace, barrelPlace;
        private float lit, heat, raised;

        // The mist has to follow a lamp that is put out and lit again, and to settle where a barrel was broken.
        private bool CheckProps(double now, EntityManager server, int floor)
        {
            void Require(bool ok, string what) { if (!ok) throw new InvalidOperationException($"Mist props, floor {floor}: {what}"); }
            if (propStep < 0)
            {
                FindProps(server);
                propStep = 0;
                if (lamp != Entity.Null) PlaceHero(server,lampPlace-new float3(0,.8f,0)+Beside(server,lampPlace)*1.2f,now,alive ? 0 : 24);
                propAt = now+3;
                return false;
            }
            if (now < propAt) return false;
            propAt = now+1.5;
            switch (propStep++)
            {
                case 0:
                    if (lamp == Entity.Null) { Debug.Log($"[RaidSample] mist props floor={floor}: no lamp to switch"); propStep = 3; return false; }
                    lit = mist.ReviewLamps.ReviewLight(lampPlace);
                    heat = mist.ReviewLamps.ReviewHeat(lampPlace);
                    PropPicture(server,lampPlace,$"lamp{floor}-0-lit");
                    server.SetComponentData(lamp,new WorldLight { Dark = true });
                    return false;
                case 1:
                    float dark = mist.ReviewLamps.ReviewLight(lampPlace), cold = mist.ReviewLamps.ReviewHeat(lampPlace);
                    PropPicture(server,lampPlace,$"lamp{floor}-1-out");
                    Debug.Log(FormattableString.Invariant($"[RaidSample] mist lamp floor={floor}: lit={lit:F4} out={dark:F4} heat={heat:F2} out={cold:F2}"));
                    Require(dark < lit*.9f,"a lamp that was put out still lights the mist");
                    Require(heat > .1f && cold < heat*.5f,"the mist does not follow the heat of a lamp");
                    server.SetComponentData(lamp,new WorldLight { Dark = false });
                    return false;
                case 2:
                    float again = mist.ReviewLamps.ReviewLight(lampPlace);
                    PropPicture(server,lampPlace,$"lamp{floor}-2-again");
                    Debug.Log(FormattableString.Invariant($"[RaidSample] mist lamp floor={floor}: lit again={again:F4}"));
                    Require(Mathf.Abs(again-lit) < .02f*lit,"a lamp that was lit again does not light the mist as before");
                    return false;
                case 3:
                    if (barrel == Entity.Null) { Debug.Log($"[RaidSample] mist props floor={floor}: no barrel in the mist"); propStep = -1; return true; }
                    PlaceHero(server,barrelPlace-new float3(0,.6f,0)+Beside(server,barrelPlace)*2,now,alive ? 0 : 24);
                    return false;
                case 4:
                    raised = mist.ReviewProps.ReviewMark(barrelPlace);
                    PropPicture(server,barrelPlace,$"barrel{floor}-0-whole");
                    server.GetBuffer<PropHit>(barrel).Add(new PropHit { Amount = 10000 });
                    return false;
            }
            float left = mist.ReviewProps.ReviewMark(barrelPlace);
            PropPicture(server,barrelPlace,$"barrel{floor}-1-broken");
            Debug.Log(FormattableString.Invariant($"[RaidSample] mist barrel floor={floor}: raised={raised:F2} after={left:F2}"));
            Require(left < raised*.6f,"the mist still rises around a broken barrel");
            propStep = -1;
            return true;
        }

        private void FindProps(EntityManager server)
        {
            lamp = barrel = Entity.Null;
            using var query = server.CreateEntityQuery(ComponentType.ReadOnly<FloorProp>(),ComponentType.ReadOnly<LocalTransform>());
            using var props = query.ToEntityArray(Allocator.Temp);
            float3 Place(Entity prop) => server.GetComponentData<LocalTransform>(prop).Position;
            var barrels = new List<Entity>();
            foreach (var prop in props)
            {
                if (server.HasComponent<WorldLight>(prop) && lamp == Entity.Null) { lamp = prop; lampPlace = Place(prop); }
                if (server.HasComponent<Breakable>(prop) && server.GetComponentData<Breakable>(prop).Remaining > 0) barrels.Add(prop);
            }
            // One that stands alone. Others around it would keep the mist up.
            float Alone(Entity prop) => barrels.Where(other => other != prop).Select(other => math.distance(Place(other),Place(prop))).DefaultIfEmpty(100).Min();
            barrel = barrels.Where(prop => mist.ReviewProps.ReviewMark(Place(prop)) > .2f).OrderByDescending(Alone).FirstOrDefault();
            if (barrel != Entity.Null) barrelPlace = Place(barrel);
        }

        // The way to the most open side of a prop.
        private static float3 Beside(EntityManager server, float3 prop)
        {
            var grid = RaidPlayerSample.ReadOne<NavGrid>(server);
            return Quaternion.Euler(0,WalkPath.LongestView(grid,grid.Index(prop)),0)*Vector3.forward;
        }

        private void PropPicture(EntityManager server, float3 prop, string name)
        {
            Vector3 eye = prop+Beside(server,prop)*3+new float3(0,.9f,0);
            TakePicture(eye,Quaternion.LookRotation((Vector3)prop-eye),name,400,true,false,true);
        }
    }
}
#endif
