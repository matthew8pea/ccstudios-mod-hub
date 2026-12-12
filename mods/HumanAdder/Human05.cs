// ===========================================================
//  HUMAN 05
//
//  1. Type a name between the quotes on the "name" line.
//     (Leave it empty and this human is OFF.)
//  2. Edit the picture files in  humans/human05  to change the look.
//     skin.png = outside, flesh.png = gore, bone.png = skeleton.
//  3. Save, then reload mods in the game.
// ===========================================================

namespace Mod
{
    public static class Human05
    {
        public static void Add()
        {
            string name        = "";
            string description = "My custom human.";

            // Optional custom blood colour. Change false to true to use it.
            // Numbers are 0 to 255 (red, green, blue).
            bool customBlood = false;
            int red   = 150;
            int green = 0;
            int blue  = 0;

            // ---- don't edit below this line ----
            HumanAdder.Add(name, description, "humans/human05", customBlood, red, green, blue);
        }
    }
}
