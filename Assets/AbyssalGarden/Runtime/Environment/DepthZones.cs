// The five ocean depth zones. Unity depths are compressed (the world is about 560 m deep) and mapped onto the real
// ocean's 11 km for the depth gauge.
using UnityEngine;

namespace AbyssalGarden
{
    public struct DepthZone
    {
        public string name, scientific, blurb;
        public float top, bottom;          // Unity metres (y)
        public float realTop, realBottom;  // real ocean metres
        public float tempTop, tempBottom;  // degrees C
    }

    public static class DepthZones
    {
        public static readonly DepthZone[] All =
        {
            new DepthZone { name = "Sunlight Zone", scientific = "Epipelagic", blurb = "Kelp forests, light rays and caustics",
                top = 0, bottom = -62, realTop = 0, realBottom = 200, tempTop = 22, tempBottom = 15 },
            new DepthZone { name = "Twilight Zone", scientific = "Mesopelagic", blurb = "The light fades to blue. Sea fans, lanternfish, pale jellies",
                top = -62, bottom = -160, realTop = 200, realBottom = 1000, tempTop = 15, tempBottom = 4 },
            new DepthZone { name = "Midnight Zone", scientific = "Bathypelagic", blurb = "No sunlight reaches here. Only bioluminescence",
                top = -160, bottom = -300, realTop = 1000, realBottom = 4000, tempTop = 4, tempBottom = 2.5f },
            new DepthZone { name = "Abyssal Zone", scientific = "Abyssopelagic", blurb = "The abyssal plain: hydrothermal vents, tube worms, glass sponges",
                top = -300, bottom = -421, realTop = 4000, realBottom = 6000, tempTop = 2.5f, tempBottom = 1.5f },
            new DepthZone { name = "Hadal Zone", scientific = "Hadopelagic", blurb = "The trench, and the glowing garden at its floor",
                top = -421, bottom = -575, realTop = 6000, realBottom = 11000, tempTop = 1.5f, tempBottom = 2.5f },
        };

        // top / bottom above are in design space (the original world). These functions take a WORLD y
        // (as the camera / submarine has it) and work at any World Scale.

        /// <summary>World y of the top of zone i.</summary>
        public static float WorldTop(int i) => Layout.WorldY(All[i].top);
        /// <summary>World y of the bottom of zone i.</summary>
        public static float WorldBottom(int i) => Layout.WorldY(All[i].bottom);

        public static int IndexAt(float y) => IndexAtDesign(Layout.DesignY(y));

        static int IndexAtDesign(float y)
        {
            for (int i = 0; i < All.Length; i++) if (y > All[i].bottom) return i;
            return All.Length - 1;
        }

        public static float RealDepth(float y)
        {
            y = Layout.DesignY(y);
            var z = All[IndexAtDesign(y)];
            return Mathf.Lerp(z.realTop, z.realBottom, Mathf.InverseLerp(z.top, z.bottom, Mathf.Min(y, 0)));
        }

        public static float Temperature(float y)
        {
            y = Layout.DesignY(y);
            var z = All[IndexAtDesign(y)];
            return Mathf.Lerp(z.tempTop, z.tempBottom, Mathf.InverseLerp(z.top, z.bottom, Mathf.Min(y, 0)));
        }

        /// <summary>Pressure in atmospheres at a real depth.</summary>
        public static float Pressure(float realDepth) => 1 + realDepth / 10.06f;
    }
}
