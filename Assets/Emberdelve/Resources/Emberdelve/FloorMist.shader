// Mist that lies on the floor (FloorMistPass.cs draws it). Pass 4 first draws the drifting banks and the lamp light on them into two maps
// of the whole floor. Passes 0 to 3 read these maps instead of working them out at every step. They draw into a picture of half the
// width and height, over the depth pass 5 picks for it. Pass 6 lays this picture over the scene without bleeding over edges.
// pass 0 adds up the low layers along the view ray and gives the soft body,
// pass 1 draws see-through low-poly sheets close to the floor and gives moving detail,
// pass 2 adds up the thin layer that runs down the stairs, pass 3 the puffs that roll over the edges (MistGround.cs).
// The main floor and the pits have a layer each. Nothing lies below the floor of a layer, so no wall under an edge catches mist.
Shader "Hidden/Emberdelve/FloorMist"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZTest Always
        ZWrite Off
        Blend One SrcAlpha, Zero SrcAlpha // see Veil

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        #define REACH 45.0
        #define NOISE_SIZE 64.0 // as in FloorMistPass.cs
        float4 _MistTint;   // rgb linear colour, a = share of the light behind it that the mist picks up
        float4 _MistShape;  // x density per metre at the floor, y layer height in metres, z raggedness 0-1, w how many times denser it is below the main floor
        float4 _MistRoom;   // xy world origin of the map, z 1 / its size, w clock in seconds
        float4 _MistGround; // lowest and highest main floor, lowest and highest pit
        TEXTURE2D(_MistNoise);
        TEXTURE2D(_MistLight); // light of all lamps on the layer, walls included (MistLamps.cs)
        TEXTURE2D(_MistHeat); // how much the fires dry the mist up, r on the main floor, g on the lowest (MistLamps.cs)
        TEXTURE2D(_MistMap); // r walls nearby, g props standing here, b how far this spot lies under the main floor, a low mist in a pit (MistProps.cs)
        TEXTURE2D(_MistFloor); // r height of the main floor, g how much of its layer is here, b and a the same for the pits (MistGround.cs)

        TEXTURE2D(_MistBanks); // rg bank of the main floor, ba of the pits, see Bank() (pass 4)
        TEXTURE2D(_MistGlow);  // light of the lamps with its slow flicker, a as b of _MistMap (pass 4)

        TEXTURE2D_FLOAT(_MistDepth); // depth of the scene for the half-size picture (pass 5)

        // Four places in a square take turns. Pass 6 averages every such square, so no grain is left.
        float Turn(float4 positionCS) { int2 p = int2(positionCS.xy) & 1; return p.y ? (p.x ? .375 : .875) : (p.x ? .625 : .125); }
        float DepthAt(float4 positionCS) { return LOAD_TEXTURE2D_LOD(_MistDepth, int2(positionCS.xy), 0).r; }

        // Smooth value noise from one bilinear fetch: the texture holds the random lattice.
        float Puffs(float2 p)
        {
            float2 cell = floor(p), f = p - cell;
            f = f * f * (3 - 2 * f);
            return SAMPLE_TEXTURE2D_LOD(_MistNoise, sampler_LinearRepeat, (cell + f + .5) / NOISE_SIZE, 0).r;
        }

        float4 MistMap(float2 xz) { return SAMPLE_TEXTURE2D_LOD(_MistMap, sampler_LinearClamp, (xz - _MistRoom.xy) * _MistRoom.z, 0); }
        // Height of the floor under a layer and how much of the layer is here. pit: 0 main floor, 1 pits.
        float2 MistFloor(float2 xz, float pit)
        {
            float4 floors = SAMPLE_TEXTURE2D_LOD(_MistFloor, sampler_LinearClamp, (xz - _MistRoom.xy) * _MistRoom.z, 0);
            return pit > .5 ? floors.ba : floors.rg;
        }
        #define TALLEST 4.4 // of the layer height: no bank rises over it

        // The bank over a spot. x its height in metres, y density at the floor, 1 for an average spot.
        // Leaning the pattern with height keeps the banks from looking like vertical columns.
        float2 Bank(float2 xz, float y, float pit)
        {
            float4 banks = SAMPLE_TEXTURE2D_LOD(_MistBanks, sampler_LinearClamp, (xz + y * float2(.9, -.65) - _MistRoom.xy) * _MistRoom.z, 0);
            return pit > .5 ? banks.ba : banks.rg;
        }

        // Light of the lamps that the mist scatters towards the eye. a: how far the main floor lies lower here.
        float4 Glow(float3 p) { return SAMPLE_TEXTURE2D_LOD(_MistGlow, sampler_LinearClamp, (p.xz - _MistRoom.xy) * _MistRoom.z, 0); }

        // Share of the drops that the heat of the fires leaves. x main floor, y the lowest.
        float2 Undried(float2 xz) { return exp(-max(SAMPLE_TEXTURE2D_LOD(_MistHeat, sampler_LinearClamp, (xz - _MistRoom.xy) * _MistRoom.z, 0).rg, 0)); }

        struct Maps { float4 banks : SV_Target0; float4 glow : SV_Target1; };

        float2 BankOf(float2 xz, float4 map, float pit, float undried)
        {
            // Everything drifts slowly in different directions and curls a little. The pits have a pattern of their own.
            float clock = _MistRoom.w;
            float2 q = xz + pit * 31 + .45 * float2(sin(xz.y * .5 + clock * .45), sin(xz.x * .43 - clock * .38));
            float billow = Puffs(q * .19 + clock * float2(.055, .035));
            float wisp = Puffs(q * .7 - clock * float2(.16, .21)) * .6
                       + Puffs(q * 1.9 + clock * float2(.42, -.3)) * .4;
            // A few bald patches where the floor shows through. Fewer under the main floor, where the mist gathers.
            float low = max(map.b, pit), sunk = low * saturate(_MistShape.w - 1);
            float bald = smoothstep(.33, .45, Puffs(q * .13 - clock * float2(.03, .02) + 17) * .6 + wisp * .4);
            float bank = smoothstep(.36 * _MistShape.z, lerp(1, .68, _MistShape.z), billow * .62 + wisp * .38);
            bank = lerp(bank, 1, .45 * sunk);
            // Low and dense in the middle of a room, taller and thinner along its walls. Evenly a little taller in a pit.
            float wall = saturate(map.r + (billow - .5) * .5) * (1 - .6 * pit);
            float lift = _MistShape.y * lerp(.62, 1.55, wall) * lerp(1, .35 + 1.3 * bank, _MistShape.z) * (1 + .35 * pit);
            float dense = lerp(1.8, .5, wall) * lerp(1, .5 + 1.4 * bank, _MistShape.z);
            // Around barrels, chests and rubble it creeps up unevenly.
            lift += map.g * .55 * wisp;
            dense *= (1 + map.g * .7) * lerp(1, _MistShape.w, low) * lerp(1, lerp(.05 + .35 * sunk, 1, bald), _MistShape.z);
            // Towards a fire the drops evaporate: the mist thins out and sinks, in wisps and without an edge.
            undried = pow(undried, .6 + .8 * wisp);
            lift *= lerp(.45, 1, undried);
            dense *= undried;
            // In a pit no bank stands over the last steps of the stairs, in a sunken hall none over the blocks there.
            return float2(clamp(3 * lift, .1, _MistShape.y * TALLEST) * (1 - .55 * pit * map.a), dense);
        }

        Maps Drift(float2 xz)
        {
            float4 map = MistMap(xz);
            float3 light = SAMPLE_TEXTURE2D_LOD(_MistLight, sampler_LinearClamp, (xz - _MistRoom.xy) * _MistRoom.z, 0).rgb;
            Maps maps;
            float2 undried = Undried(xz);
            maps.banks = float4(BankOf(xz, map, 0, undried.x), BankOf(xz, map, 1, undried.y));
            maps.glow = float4(max(light, 0) * (.86 + .28 * Puffs(xz * .16 + _MistRoom.w * float2(2.1, 1.6))), map.b);
            return maps;
        }

        // below: part of the mist that lies under the main floor. There it hides the stone instead of taking its colour.
        struct Layer
        {
            half4 light : SV_Target0;  // rgb light of the mist, a share of the scene that is left uncovered
            half4 pickup : SV_Target1; // r share of the scene the mist takes its colour from, a as above for the blending
        };
        Layer Veil(float cover, half3 glow, float below)
        {
            below *= saturate(_MistShape.w - 1);
            Layer o;
            o.light = half4((_MistTint.rgb * (1 + .45 * below) + glow) * cover, 1 - cover);
            o.pickup = half4(_MistTint.a * (1 - .7 * below) * cover, 0, 0, 1 - cover);
            return o;
        }

        float Far(float span) { return saturate(1.6 - 1.6 * span / REACH); }

        #define STRIDES 30
        #define PIT_STRIDES 26
        #define BODY .65 // its part of the density
        struct ScreenPoint { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
        ScreenPoint FullScreen(uint id : SV_VertexID)
        {
            ScreenPoint o;
            o.positionCS = GetFullScreenTriangleVertexPosition(id);
            o.uv = GetFullScreenTriangleTexCoord(id);
            return o;
        }

        // Adds one layer along the ray. rgb light, a amount. Density falls with height as (1 - y / top)^2. Its sum over a stride
        // is exact, so the few strides neither band nor speckle.
        void AddLayer(float3 eye, float3 ray, float span, float2 floors, float pit, int strides, float dither, inout float4 sum, inout float below)
        {
            if (floors.x > floors.y) return;
            float slope = abs(ray.y) < 1e-4 ? 1e-4 : ray.y, tallest = _MistShape.y * TALLEST;
            float2 bounds = (float2(floors.x, floors.y + tallest) - eye.y) / slope;
            float from = max(0, min(bounds.x, bounds.y)), to = min(min(span, REACH), max(bounds.x, bounds.y));
            if (to <= from) return;
            // Looking down at the floor the way through the mist is short and a few strides do.
            strides = min(strides, 5 + (int)(3 * (to - from)));
            // Strides grow with distance: the shapes near the camera stay crisp, the far mist needs only its total.
            float last = from;
            float2 before = MistFloor(eye.xz + ray.xz * from, pit);
            before.x = eye.y + ray.y * from - before.x;
            [loop] for (int i = 1; i <= strides; ++i)
            {
                float s = (i < strides ? i - dither : i) / (float)strides, t = from + (to - from) * lerp(s, s * s, .7);
                // Height over the floor and share of the layer at both ends. In between they change evenly, so a step in the
                // floor gives no comb of strides.
                float2 now = MistFloor(eye.xz + ray.xz * t, pit);
                now.x = eye.y + ray.y * t - now.x;
                float2 y = float2(before.x, now.x);
                float share = .5 * (before.y + now.y);
                [branch] if (share > .01 && min(y.x, y.y) < tallest && max(y.x, y.y) > 0)
                {
                    float at = lerp(last, t, .5);
                    float3 p = eye + ray * at;
                    float2 bank = Bank(p.xz, clamp(.5 * (y.x + y.y), 0, tallest), pit);
                    float2 left = 1 - saturate(y / bank.x);
                    float rise = abs(y.x - y.y), mean = saturate(1 - max(.5 * (y.x + y.y), 0) / bank.x);
                    float part = rise > .02 ? abs(left.x * left.x * left.x - left.y * left.y * left.y) * bank.x / (3 * rise) : mean * mean;
                    float here = part * bank.y * share * Far(at) * (t - last);
                    float4 glow = Glow(p);
                    sum += float4(glow.rgb * here, here);
                    below += max(glow.a, pit) * here;
                }
                last = t;
                before = now;
            }
        }

        Layer March(ScreenPoint input)
        {
            float2 uv = input.uv;
            float depth = DepthAt(input.positionCS);
            #if !UNITY_REVERSED_Z
                depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
            #endif
            float3 eye = _WorldSpaceCameraPos;
            float3 ray = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP) - eye;
            float span = length(ray);
            ray /= max(span, 1e-4);
            float dither = Turn(input.positionCS);
            float4 sum = 0;
            float below = 0;
            AddLayer(eye, ray, span, _MistGround.xy, 0, STRIDES, dither, sum, below);
            AddLayer(eye, ray, span, _MistGround.zw, 1, PIT_STRIDES, dither, sum, below);
            return Veil(1 - exp(-sum.a * (_MistShape.x * BODY)), sum.rgb / max(sum.a, 1e-4), below / max(sum.a, 1e-4));
        }
        ENDHLSL

        Pass
        {
            Name "Body"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FullScreen
            #pragma fragment March
            ENDHLSL
        }

        Pass
        {
            Name "Sheets"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Sheet
            #pragma fragment Mist
            // The next three as in FloorMistPass.cs.
            #define SHEETS 7     // over the main floor
            #define PIT_SHEETS 4 // over the pits
            #define CELLS 40
            #define CELL 2.0
            #define LOW .38    // their height, 1 fills the layer
            #define DETAIL .9  // their part of the density
            struct SheetPoint { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 slab : TEXCOORD1; };

            SheetPoint Sheet(uint id : SV_VertexID, uint sheet : SV_InstanceID)
            {
                float2 xz = (floor(_WorldSpaceCameraPos.xz / CELL) - CELLS / 2 + float2(id % (CELLS + 1), id / (CELLS + 1))) * CELL;
                float4 map = MistMap(xz);
                float pit = sheet >= SHEETS, level = pit > .5 ? (sheet - SHEETS + .5) / PIT_SHEETS : (sheet + .5) / SHEETS;
                float ground = MistFloor(xz, pit).x;
                // Sheets crowd near the floor. Their corners bob, which folds the low-poly surface.
                float tall = _MistShape.y * 2.6 * (1 + .35 * pit);
                float bob = lerp(.55, 1.45, Puffs(xz * .31 + _MistRoom.w * float2(.09, -.07) + sheet * 3.7)) * lerp(.8, 1.5, map.r) * LOW;
                SheetPoint o;
                o.positionWS = float3(xz.x, ground + tall * level * sqrt(level) * bob, xz.y);
                o.slab.x = tall * 1.5 * sqrt(level) / (pit > .5 ? PIT_SHEETS : SHEETS) * bob;
                // A sheet stretched over a step would show as a slanted veil. It vanishes there.
                float4 rise = float4(MistFloor(xz + float2(CELL, 0), pit).x, MistFloor(xz - float2(CELL, 0), pit).x, MistFloor(xz + float2(0, CELL), pit).x, MistFloor(xz - float2(0, CELL), pit).x);
                float4 slant = float4(MistFloor(xz + CELL, pit).x, MistFloor(xz - CELL, pit).x, MistFloor(xz + float2(CELL, -CELL), pit).x, MistFloor(xz + float2(-CELL, CELL), pit).x);
                rise = max(abs(rise - ground), abs(slant - ground));
                o.slab.y = saturate(1.6 - 5 * max(max(rise.x, rise.y), max(rise.z, rise.w)));
                o.slab.z = pit;
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }
            Layer Mist(SheetPoint input)
            {
                float3 p = input.positionWS;
                float2 ground = MistFloor(p.xz, input.slab.z);
                float share = ground.y * input.slab.y;
                if (share <= .01) discard;
                float gap = LinearEyeDepth(DepthAt(input.positionCS), _ZBufferParams) - LinearEyeDepth(p, UNITY_MATRIX_V);
                if (gap <= 0) discard;
                float3 ray = p - _WorldSpaceCameraPos;
                float span = length(ray), y = max(p.y - ground.x, 0);
                float2 bank = Bank(p.xz, y, input.slab.z);
                // Each sheet stands for the slab of air around it, longer when it is seen edge-on.
                float path = input.slab.x / max(abs(ray.y) / span, .05), left = saturate(1 - y / bank.x);
                float cover = 1 - exp(-left * left * bank.y * path * (_MistShape.x * DETAIL));
                float4 glow = Glow(p);
                return Veil(cover * share * saturate(gap / .4) * saturate((span - .4) / 1.4) * Far(span), glow.rgb, max(glow.a, input.slab.z));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Flow"
            Cull Front // the far sides of the box: they are there from inside as well
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Run
            #pragma fragment Mist
            TEXTURE2D(_MistSteps); // heights and sides of every flight (MistGround.cs)
            float4 _MistSteps_TexelSize;
            #define FLOW 3.7 // its density in parts of that of the floor
            struct RunPoint
            {
                float4 positionCS : SV_POSITION;
                nointerpolation float3 flight : TEXCOORD0; // way down, row in _MistSteps
                nointerpolation float4 run : TEXCOORD1;    // where it begins, its length, height of both ends
                nointerpolation float4 slab : TEXCOORD2;   // right, left, lowest and highest over the line between the ends
                nointerpolation float rows : TEXCOORD3;
                float3 positionWS : TEXCOORD4;
            };

            RunPoint Run(float3 position : POSITION, float4 flight : TEXCOORD0)
            {
                RunPoint o;
                o.flight = flight.xyz;
                o.run = LOAD_TEXTURE2D_LOD(_MistSteps, int2(0, flight.z + 2.5), 0);
                o.slab = LOAD_TEXTURE2D_LOD(_MistSteps, int2(1, flight.z + 2.5), 0);
                o.rows = LOAD_TEXTURE2D_LOD(_MistSteps, int2(2, flight.z + 2.5), 0).x;
                o.positionWS = position;
                o.positionCS = TransformWorldToHClip(position);
                // A flight out of reach is not drawn at all.
                float2 middle = flight.xy * (o.run.x + .5 * o.run.y) + float2(-flight.y, flight.x) * .5 * (o.slab.x + o.slab.y);
                if (distance(middle, _WorldSpaceCameraPos.xz) > REACH + .5 * o.run.y) o.positionCS = float4(0, 0, 0, 1);
                return o;
            }
            // Height of the steps, right side, left side, strength.
            float4 StepsAt(RunPoint i, float down, float row)
            {
                float2 uv = float2(saturate(down / i.run.y) * (i.rows - 1) + .5, i.flight.z + row + .5) * _MistSteps_TexelSize.xy;
                return SAMPLE_TEXTURE2D_LOD(_MistSteps, sampler_LinearClamp, uv, 0);
            }

            Layer Mist(RunPoint input)
            {
                float3 eyeWS = _WorldSpaceCameraPos, rayWS = normalize(input.positionWS - eyeWS);
                float span = LinearEyeDepth(DepthAt(input.positionCS), _ZBufferParams) / dot(rayWS, -UNITY_MATRIX_V[2].xyz);
                // x down the flight, y over the straight line between its ends, z from right to left.
                float2 way = input.flight.xy, left = float2(-way.y, way.x);
                float grade = (input.run.w - input.run.z) / input.run.y;
                float3 eye = float3(dot(eyeWS.xz, way) - input.run.x, eyeWS.y, dot(eyeWS.xz, left));
                float3 ray = float3(dot(rayWS.xz, way), rayWS.y, dot(rayWS.xz, left));
                eye.y -= input.run.z + grade * eye.x;
                ray.y -= grade * ray.x;
                float3 safe = float3(abs(ray.x) < 1e-5 ? 1e-5 : ray.x, abs(ray.y) < 1e-5 ? 1e-5 : ray.y, abs(ray.z) < 1e-5 ? 1e-5 : ray.z);
                float3 a = (float3(0, input.slab.z, input.slab.x) - eye) / safe, b = (float3(input.run.y, input.slab.w, input.slab.y) - eye) / safe;
                float3 near = min(a, b), far = max(a, b);
                float from = max(0, max(near.x, max(near.y, near.z))), to = min(min(span, REACH), min(far.x, min(far.y, far.z)));
                if (to <= from) discard;
                int strides = clamp((int)ceil((to - from) * 5), 4, 12);
                float dither = Turn(input.positionCS), last = from;
                float4 sum = 0, before = StepsAt(input, eye.x + ray.x * from, 0);
                before.x = input.run.z + grade * (eye.x + ray.x * from) - before.x + eye.y + ray.y * from;
                [loop] for (int i = 1; i <= strides; ++i)
                {
                    float t = lerp(from, to, (i < strides ? i - dither : i) / (float)strides), at = .5 * (last + t);
                    float down = eye.x + ray.x * t;
                    float4 now = StepsAt(input, down, 0);
                    now.x = input.run.z + grade * down - now.x + eye.y + ray.y * t;
                    float4 here = .5 * (before + now); // height over the steps, sides, strength
                    float2 y = float2(before.x, now.x);
                    [branch] if (here.w > .01 && min(y.x, y.y) < .85 && max(y.x, y.y) > -.3)
                    {
                        float3 p = eye + ray * at;
                        float2 inside = float2(p.z - here.y, here.z - p.z), seen = float2(eye.z - here.y, here.z - eye.z);
                        // Only close to the walls it is higher than this.
                        [branch] if (min(y.x, y.y) > .48 && min(inside.x, inside.y) > 1.1) { last = t; before = now; continue; }
                        float2 kind = StepsAt(input, p.x, 1).xy, wall = saturate(kind), drop = saturate(-kind);
                        // A wall cuts the layer off by itself. From behind it nothing may show through.
                        float2 end = lerp(smoothstep(-.1, .35, inside), smoothstep(-.18, .3, inside), drop);
                        end = lerp(end, seen > 0 ? step(-.2, inside) : smoothstep(0, .1, inside), wall);
                        // The whole pattern moves down and never back.
                        float2 q = float2(p.z * 1.1 + input.flight.z * 3.1, p.x * .9 - _MistRoom.w * .5);
                        float puff = smoothstep(.22, .7, Puffs(q) * .6 + Puffs(q * 2.3 + 11) * .4);
                        // Along a wall it creeps up in soft tongues.
                        float2 corner = wall * exp(-max(inside, 0) / .22);
                        float creep = Puffs(float2(p.x * 1.7 - _MistRoom.w * .4, p.z * .6 + here.x * .8));
                        float top = (.33 + .14 * puff) * lerp(.55, 1, min(end.x, end.y)) + max(corner.x, corner.y) * (.06 + .34 * creep);
                        float2 rest = 1 - saturate(y / top);
                        float rise = abs(y.x - y.y), mean = saturate(1 - max(here.x, 0) / top);
                        float part = rise > .02 && min(y.x, y.y) > 0 ? abs(rest.x * rest.x * rest.x - rest.y * rest.y * rest.y) * top / (3 * rise) : mean * mean;
                        float amount = part * (.34 + .42 * puff) * end.x * end.y * here.w * saturate((here.x + .3) / .15) * saturate((at - .4) / 1.1) * Far(at) * (t - last);
                        float3 place = eyeWS + rayWS * at;
                        sum += float4(Glow(place).rgb, 1) * (amount * Undried(place.xz).y);
                    }
                    last = t;
                    before = now;
                }
                // Seen from above the way through the thin layer is short. The steps at the feet would look bare next to the far ones.
                sum *= 1 + .8 * smoothstep(.35, 1, abs(ray.y));
                float deep = eyeWS.y + rayWS.y * .5 * (from + to);
                float cover = 1 - exp(-sum.a * _MistShape.x * FLOW * lerp(1, _MistShape.w, .5 * smoothstep(.1, .6, -deep)));
                return Veil(cover, sum.rgb / max(sum.a, 1e-4), 0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Falls"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Roll
            #pragma fragment Mist
            struct PuffPoint { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float4 puff : TEXCOORD1; float run : TEXCOORD2; };

            // A puff creeps to the edge, rolls over it and sinks faster and faster while it grows and dissolves.
            PuffPoint Roll(float3 lip : POSITION, float4 corner : TEXCOORD0, float4 way : TEXCOORD1)
            {
                float seed = corner.z, life = lerp(2.6, 3.8, frac(seed * 7.3)), age = frac(_MistRoom.w / life + seed * 13.7);
                float sink = saturate((age - .3) / .7), size = lerp(.15, .3, age) * lerp(.75, 1.25, frac(seed * 31.1));
                float3 p = lip;
                p.xz += way.xy * lerp(-.38, .1, 1 - (1 - age) * (1 - age));
                p.y += lerp(.1, .06, age) - way.z * sink * sink;
                // Tongues of mist wander along the edge.
                float tongue = lerp(.35, 1, smoothstep(.25, .6, Puffs(lip.xz * .8 + _MistRoom.w * float2(.11, -.08))));
                // Seen along the edge all puffs stand behind each other and would pile up to a ball.
                float2 look = normalize(p - _WorldSpaceCameraPos).xz;
                tongue *= lerp(1, .22, smoothstep(.45, .95, abs(dot(look, way.yx))));
                PuffPoint o;
                // It faces the eye and stretches as it sinks.
                o.positionWS = p + (UNITY_MATRIX_V[0].xyz * corner.x + UNITY_MATRIX_V[1].xyz * corner.y * (1 + .7 * sink)) * size;
                o.run = dot(o.positionWS.xz, abs(way.yx));
                o.puff = float4(corner.xy, seed, corner.w * tongue * smoothstep(0, .25, age) * (1 - smoothstep(.5, 1, age)));
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }
            Layer Mist(PuffPoint input)
            {
                float round = saturate(1 - dot(input.puff.xy, input.puff.xy));
                float gap = LinearEyeDepth(DepthAt(input.positionCS), _ZBufferParams) - LinearEyeDepth(input.positionWS, UNITY_MATRIX_V);
                if (gap <= 0 || round <= 0) discard;
                // All puffs share one pattern of sinking streaks, so they join into a curtain.
                float2 q = float2(input.run * 4.5, input.positionWS.y * 2.1 + _MistRoom.w * .55);
                float torn = lerp(.12, 1.1, smoothstep(.2, .8, Puffs(q) * .6 + Puffs(q * float2(2.3, 1.7) + 23) * .4));
                float span = length(input.positionWS - _WorldSpaceCameraPos);
                float cover = 1 - exp(-round * round * torn * input.puff.w * _MistShape.x * .62);
                return Veil(cover * saturate(gap / .12) * saturate((span - .5) / 1.2) * Far(span), Glow(input.positionWS).rgb, 0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Drift"
            Blend Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FullScreen
            #pragma fragment Draw
            Maps Draw(ScreenPoint input) { return Drift(_MistRoom.xy + input.uv / _MistRoom.z); }
            ENDHLSL
        }

        Pass
        {
            Name "Depth"
            Blend Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FullScreen
            #pragma fragment Pick
            float4 _MistScreen; // size of the scene, size of the half-size picture
            // The nearest and the farthest of four points take turns, so both sides of an edge are at hand for pass 6.
            float Pick(ScreenPoint input) : SV_Target
            {
                int2 at = int2(input.positionCS.xy), from = at * (int2)round(_MistScreen.xy / _MistScreen.zw), last = (int2)_MistScreen.xy - 1;
                float a = LoadSceneDepth(min(from, last)), b = LoadSceneDepth(min(from + int2(1, 0), last));
                float c = LoadSceneDepth(min(from + int2(0, 1), last)), d = LoadSceneDepth(min(from + 1, last));
                return ((at.x + at.y) & 1) ? max(max(a, b), max(c, d)) : min(min(a, b), min(c, d));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Lay over"
            Blend One SrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FullScreen
            #pragma fragment Over
            float4 _MistScreen;
            TEXTURE2D(_MistPicture);
            TEXTURE2D(_MistPickup);
            half4 Smooth(float2 at)
            {
                half4 light = SAMPLE_TEXTURE2D_LOD(_MistPicture, sampler_LinearClamp, at / _MistScreen.zw, 0);
                return half4(light.rgb, light.a + SAMPLE_TEXTURE2D_LOD(_MistPickup, sampler_LinearClamp, at / _MistScreen.zw, 0).r);
            }
            half4 Sharp(int2 at)
            {
                half4 light = LOAD_TEXTURE2D_LOD(_MistPicture, at, 0);
                return half4(light.rgb, light.a + LOAD_TEXTURE2D_LOD(_MistPickup, at, 0).r);
            }
            half4 Over(ScreenPoint input) : SV_Target
            {
                float2 at = input.positionCS.xy * _MistScreen.zw / _MistScreen.xy - .5, f = frac(at);
                int2 from = (int2)floor(at), last = (int2)_MistScreen.zw - 1;
                int2 p[4] = { clamp(from, 0, last), clamp(from + int2(1, 0), 0, last), clamp(from + int2(0, 1), 0, last), clamp(from + 1, 0, last) };
                float here = LinearEyeDepth(LoadSceneDepth(int2(input.positionCS.xy)), _ZBufferParams);
                float4 there = float4(LOAD_TEXTURE2D_LOD(_MistDepth, p[0], 0).r, LOAD_TEXTURE2D_LOD(_MistDepth, p[1], 0).r, LOAD_TEXTURE2D_LOD(_MistDepth, p[2], 0).r, LOAD_TEXTURE2D_LOD(_MistDepth, p[3], 0).r);
                float4 off = abs(float4(LinearEyeDepth(there.x, _ZBufferParams), LinearEyeDepth(there.y, _ZBufferParams), LinearEyeDepth(there.z, _ZBufferParams), LinearEyeDepth(there.w, _ZBufferParams)) - here) / here;
                // On one surface all four count by their place, at an edge those of the same depth.
                [branch] if (max(max(off.x, off.y), max(off.z, off.w)) < .03)
                    return .25 * (Smooth(at) + Smooth(at + float2(1, 0)) + Smooth(at + float2(0, 1)) + Smooth(at + 1));
                float4 w = float4((1 - f.x) * (1 - f.y), f.x * (1 - f.y), (1 - f.x) * f.y, f.x * f.y) + .01;
                w /= .004 + off;
                return (Sharp(p[0]) * w.x + Sharp(p[1]) * w.y + Sharp(p[2]) * w.z + Sharp(p[3]) * w.w) / dot(w, 1);
            }
            ENDHLSL
        }
    }
}
