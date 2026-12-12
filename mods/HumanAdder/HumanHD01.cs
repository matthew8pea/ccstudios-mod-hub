// ===========================================================
//  HD HUMAN 01   (double resolution)
//
//  Same as the normal human files, but the picture sheets are
//  twice as detailed (36 x 158 pixels instead of 18 x 79), so you
//  can paint finer details.
//
//  1. Type a name between the quotes on the "name" line.
//     (Leave it empty and this human is OFF.)
//  2. Edit the picture files in  humans/hd01
//     skin.png = outside, flesh.png = gore, bone.png = skeleton.
//     See humans/SHEET_LAYOUT_HD.png for where the body parts go.
//  3. Save, then reload mods in the game.
//
//  IMPORTANT: keep the pictures exactly 36 x 158 pixels.
// ===========================================================

namespace Mod
{
    public static class HumanHD01
    {
        public static void Add()
        {
            string name        = "StikBot";
            string description = "As seen on NTR.";

            // Optional custom blood colour. Change false to true to use it.
            // Numbers are 0 to 255 (red, green, blue).
            bool customBlood = true;
            int red   = 60;
            int green = 241;
            int blue  = 255;

            // ---- don't edit below this line ----
            HumanAdder.Add(name, description, "humans/hd01", customBlood, red, green, blue, 2f);
        }
    }
}
