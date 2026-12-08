using KurdiMart.Customers;
using KurdiMart.Localization;

namespace KurdiMart.Dialogue
{
    /// <summary>
    /// A customer's generated identity: name, age, mood, budget and personality. It is computed from
    /// the customer's synced seed, so every device builds the same profile without extra network data.
    /// </summary>
    public sealed class NpcProfile
    {
        static readonly string[] s_Moods = { "cheerful", "tired", "in_a_hurry", "bored", "grumpy", "excited", "hungry", "suspicious" };

        public int Seed { get; private set; }
        public bool Female { get; private set; }
        public int Age { get; private set; }
        public string MoodId { get; private set; }
        public long Budget { get; private set; }
        public NpcPersonality Personality { get; private set; }
        public NpcPersonalityCatalog.NpcName Name { get; private set; }

        public string DisplayName => string.IsNullOrEmpty(Name.En) ? Loc.Get("chat.customer") : Name.Display;
        public string MoodLabel => Loc.Get("mood." + MoodId);

        /// <summary>Mood text for the AI prompt (English).</summary>
        public string MoodForPrompt => MoodId.Replace('_', ' ');

        public static NpcProfile Create(int seed)
        {
            var profile = new NpcProfile { Seed = seed };
            var roll = CustomerLook.RollFor(seed);
            profile.Female = roll.Female;

            // A different stream than the look, so changing one does not reshuffle the other.
            var random = new System.Random(unchecked(seed * 31 + 7919));
            var catalog = NpcPersonalityCatalog.Current;
            if (catalog != null && catalog.Personalities != null && catalog.Personalities.Length > 0)
                profile.Personality = catalog.Personalities[random.Next(catalog.Personalities.Length)];

            var ages = profile.Personality != null ? profile.Personality.AgeRange : new UnityEngine.Vector2Int(18, 70);
            profile.Age = random.Next(ages.x, ages.y + 1);
            profile.MoodId = s_Moods[random.Next(s_Moods.Length)];
            profile.Budget = (20 + random.Next(0, 280)) * 1000L;

            if (catalog != null && catalog.Names != null && catalog.Names.Length > 0)
            {
                // Pick among names of the matching gender.
                var matching = 0;
                foreach (var name in catalog.Names)
                {
                    if (name.Female == profile.Female)
                        matching++;
                }
                var pick = random.Next(System.Math.Max(1, matching));
                foreach (var name in catalog.Names)
                {
                    if (name.Female != profile.Female && matching > 0)
                        continue;
                    if (pick-- == 0)
                    {
                        profile.Name = name;
                        break;
                    }
                }
            }
            return profile;
        }

        /// <summary>Patience multiplier from personality and mood.</summary>
        public float PatienceFactor
        {
            get
            {
                var factor = Personality != null ? Personality.PatienceMultiplier : 1f;
                if (MoodId == "in_a_hurry" || MoodId == "grumpy")
                    factor *= 0.8f;
                else if (MoodId == "cheerful" || MoodId == "bored")
                    factor *= 1.15f;
                return factor;
            }
        }

        public float Temper => Personality != null ? Personality.Temper : 0.5f;
    }
}
