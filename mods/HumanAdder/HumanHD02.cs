// ===========================================================
//  HD HUMAN 02   (double resolution)
//
//  Same as the normal human files, but the picture sheets are
//  twice as detailed (36 x 158 pixels instead of 18 x 79), so you
//  can paint finer details.
//
//  1. Type a name between the quotes on the "name" line.
//     (Leave it empty and this human is OFF.)
//  2. Edit the picture files in  humans/hd02
//     skin.png = outside, flesh.png = gore, bone.png = skeleton.
//     See humans/SHEET_LAYOUT_HD.png for where the body parts go.
//  3. Save, then reload mods in the game.
//
//  IMPORTANT: keep the pictures exactly 36 x 158 pixels.
// ===========================================================

namespace Mod
{
    public static class HumanHD02
    {
        public static void Add()
        {
            string name        = "Squid Game Guard";
            string description = "Pink Guard from Squid Games.";

            // Optional custom blood colour. Change false to true to use it.
            // Numbers are 0 to 255 (red, green, blue).
            bool customBlood = false;
            int red   = 150;
            int green = 0;
            int blue  = 0;

            // ---- don't edit below this line ----
            HumanAdder.Add(name, description, "humans/hd02", customBlood, red, green, blue, 2f);
        }
    }
}
