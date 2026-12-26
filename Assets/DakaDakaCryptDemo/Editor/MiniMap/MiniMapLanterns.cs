using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        private static void BakeGuideLamps(MiniModule m)
        {
            foreach (var lamp in CryptRaidLighting.Fixtures(m.id))
            {
                Vector3 wick = m.W(lamp.Wick);
                if (lamp.Wall) VotiveBowl(m.g, wick, lamp.normal);
                else RailLantern(m.g, wick);

                // Below the particle threshold. Keep these tongues in the existing flame
                // submesh and leave the room generator's random stream untouched.
                float seed = lamp.anchor.x * 2.71f + lamp.anchor.z;
                KitTongue(m.g, wick, lamp.Wall ? .197f : .155f, lamp.Wall ? .051f : .036f,
                    new Vector2(.013f, -.012f), seed, false, KitFlameWarm);
                KitTongue(m.g, wick, .104f, .022f, new Vector2(-.021f, .014f),
                    seed + .7f, false, KitFlameCore);
            }
        }

        // A vented, six-sided lamp. The narrow shoe bears on the rail, the catch tray
        // flares out over it. All dimensions below are relative to the tip of the wick.
        private static void RailLantern(Geo g, Vector3 wick)
        {
            Color32 black = C(73, 65, 55, 2), gilt = C(181, 125, 62, 2);
            Vector3 Y(float y) => wick + Vector3.up * y;
            void Band(float y, float h, float a, float b, Color32 metal) =>
                KitRoundBand(g, Y(y), h, a, b, 6, metal, .035f, .22f);
            Block(g, Y(-.122f), V3(.151f,.041f,.151f), Quaternion.identity, black, .006f);
            Band(-.105f, .047f, .063f, .139f, C(157, 145, 126, 2));
            KitDripPan(g, Y(-.058f), .162f, .024f, 6);
            Band(-.035f, .018f, .16f, .156f, C(235, 211, 165, 2));
            Limb(g, Y(-.04f), Y(.008f), .026f, .014f, black, 0);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3;
                Vector3 radial = V3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Vector3 side = Vector3.Cross(Vector3.up, radial);
                Vector3 p = radial * .136f;
                Limb(g, Y(-.036f)+p, Y(.246f)+p, .009f, .008f, black, 0);
                // Split each upright into a pointed arch under the eaves.
                foreach (float s in new[]{-1f, 1f})
                    Limb(g, Y(.166f)+p, Y(.24f)+p*.75f + side*(s*.06f), .006f, .006f, gilt, 0);
                Limb(g, Y(.235f)+radial*.112f, Y(.291f)+radial*.089f, .012f, .009f, black, 0);
                Limb(g, Y(.276f)+radial*.167f, Y(.394f)+radial*.039f, .006f, .005f, gilt, 0);
            }
            Band(.224f, .02f, .153f, .15f, C(220,193,142,2));
            // Open smoke gap between the collar and the folded cap.
            Band(.27f, .012f, .17f, .167f, C(200,158,92,2));
            Band(.282f, .111f, .167f, .039f, C(146,143,133,2));
            Band(.393f, .024f, .039f, .027f, C(242,212,160,2));
            Block(g, Y(.417f), V3(.05f,.028f,.05f), Quaternion.identity, black, .005f);
            Vector3 Loop(int i)
            {
                float a = i * Mathf.PI / 5;
                return Y(.477f-.056f*Mathf.Cos(a)) + Vector3.right*(.05f*Mathf.Sin(a));
            }
            for (int i=0; i<10; i++) Limb(g, Loop(i), Loop(i+1), .006f, .006f, gilt, 0);
        }

        // Wall-mounted oil cup with a studded escutcheon, an arm and a forged knee.
        private static void VotiveBowl(Geo g, Vector3 wick, Vector3 normal)
        {
            Color32 iron = C(79,70,62,2), brass = C(190,131,67,2);
            Quaternion turn = Quaternion.LookRotation(normal);
            Vector3 P(float x, float y, float z) => wick + turn * V3(x,y,z);
            FacedBlock(g, P(0,-.076f,-.312f), V3(.216f,.463f,.047f), turn,
                C(182,164,144,10), Forging, .017f);
            FacedBlock(g, P(0,.098f,-.284f), V3(.154f,.154f,.02f), turn * Quaternion.Euler(0,0,45),
                C(221,176,109,10), GateRose, .008f);
            foreach (float side in new[]{-1f,1f})
            {
                Limb(g, P(side*.086f,-.259f,-.29f), P(side*.086f,.056f,-.29f), .008f,.009f,brass,0);
                foreach (float y in new[]{-.267f,.057f})
                    Limb(g, P(side*.086f,y,-.294f), P(side*.086f,y,-.267f), .016f,.009f,brass,0);
            }
            Limb(g, P(0,-.144f,-.296f), P(0,-.144f,.025f), .023f,.019f,iron,0);
            Limb(g, P(0,-.28f,-.294f), P(0,-.235f,-.159f), .014f,.014f,brass,0);
            Limb(g, P(0,-.235f,-.159f), P(0,-.146f,-.085f), .014f,.012f,brass,0);
            KitRoundBand(g, P(0,-.153f,0), .039f, .049f,.061f, 10, C(189,156,111,2), .04f,.22f);
            KitRoundBand(g, P(0,-.114f,0), .064f, .061f,.147f, 10, C(201,176,145,2), .04f,.22f);
            KitDripPan(g, P(0,-.05f,0), .188f, .026f, 10);
            Limb(g, P(0,-.029f,0), P(0,.007f,0), .038f,.017f,iron,0);
            for (int i=0; i<10; i++)
            {
                float a = i * Mathf.PI / 5;
                Vector3 v = V3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Limb(g, P(0,-.115f,0)+v*.061f, P(0,-.037f,0)+v*.16f, .006f,.009f,brass,0);
                if (i%2 == 0) Limb(g, P(0,-.04f,0)+v*.157f, P(0,.045f,0)+v*.185f, .019f,.003f,iron,0);
            }
        }
    }
}
