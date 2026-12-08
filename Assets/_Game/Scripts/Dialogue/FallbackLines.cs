using KurdiMart.Core;

namespace KurdiMart.Dialogue
{
    /// <summary>Quick-chat buttons in the chat panel.</summary>
    public enum QuickChat : byte
    {
        None,
        Hello,
        NeedBag,
        PriceTotal,
        OutOfStock,
        ThankYou,
        GetOut,
        Shove,
        Rob
    }

    /// <summary>
    /// The pre-written line library (keys in ui_strings.tsv, translated to en / ar / ckb). Used when
    /// the AI is off, slow or broken, so NPCs always talk. {0} = product, {1} = amount.
    /// </summary>
    public static class FallbackLines
    {
        static readonly string[] s_Hello = { "bubble.hello_1", "bubble.hello_2", "bubble.hello_3" };
        static readonly string[] s_Thanks = { "bubble.thanks_1", "bubble.thanks_2", "bubble.thanks_3" };

        public static string Pick(NpcEvent e, QuickChat quick, RoastLevel roast, System.Random random)
        {
            var keys = Keys(e, quick, roast);
            return keys[random.Next(keys.Length)];
        }

        static string[] Keys(NpcEvent e, QuickChat quick, RoastLevel roast)
        {
            var savage = roast == RoastLevel.Savage;
            var polite = roast == RoastLevel.Off;
            switch (e)
            {
                case NpcEvent.Greeting: return s_Hello;
                case NpcEvent.Overpriced:
                    return polite ? new[] { "npc.polite.overpriced" }
                        : savage ? new[] { "npc.savage.overpriced_1", "npc.savage.overpriced_2", "bubble.too_expensive_3" }
                        : new[] { "bubble.too_expensive_1", "bubble.too_expensive_2", "bubble.too_expensive_3" };
                case NpcEvent.SlightlyExpensive: return new[] { "bubble.bit_expensive" };
                case NpcEvent.Cheap: return new[] { "bubble.cheap" };
                case NpcEvent.NotFound: return new[] { "bubble.not_found" };
                case NpcEvent.SoldOut: return new[] { "bubble.sold_out" };
                case NpcEvent.EmptyStore: return new[] { "bubble.empty_store" };
                case NpcEvent.ShortChange:
                    return polite ? new[] { "npc.polite.short_change" }
                        : savage ? new[] { "npc.savage.short_change" } : new[] { "bubble.short_change_1" };
                case NpcEvent.ShortChangeAgain:
                    return polite ? new[] { "npc.polite.short_change" }
                        : savage ? new[] { "npc.savage.short_change_again" } : new[] { "bubble.short_change_2" };
                case NpcEvent.TooMuchChange: return new[] { "bubble.too_much_change" };
                case NpcEvent.SlowService:
                    return polite ? new[] { "npc.polite.slow" }
                        : savage ? new[] { "npc.savage.slow", "npc.slow_2" } : new[] { "npc.slow_1", "npc.slow_2" };
                case NpcEvent.GaveUpWaiting:
                    return polite ? new[] { "npc.polite.gave_up" }
                        : savage ? new[] { "npc.savage.gave_up", "bubble.too_slow" } : new[] { "bubble.queue_too_long", "bubble.too_slow" };
                case NpcEvent.NoRegister: return new[] { "bubble.no_register" };
                case NpcEvent.Shoved:
                    return polite ? new[] { "npc.polite.shoved" }
                        : savage ? new[] { "npc.savage.shoved", "npc.shoved_2" } : new[] { "npc.shoved_1", "npc.shoved_2" };
                case NpcEvent.RobberyAttempt:
                    return polite ? new[] { "npc.polite.robbed" } : new[] { "npc.robbed_1", "npc.robbed_2" };
                case NpcEvent.Insulted:
                    return polite ? new[] { "npc.polite.insulted" }
                        : savage ? new[] { "npc.savage.insulted", "npc.insulted_2" } : new[] { "npc.insulted_1", "npc.insulted_2" };
                case NpcEvent.GoodService: return s_Thanks;
                case NpcEvent.MehService: return new[] { "bubble.thanks_meh" };
                default:
                    switch (quick)
                    {
                        case QuickChat.Hello: return s_Hello;
                        case QuickChat.NeedBag: return new[] { "npc.bag_1", "npc.bag_2" };
                        case QuickChat.PriceTotal: return new[] { "npc.price_ok_1", "npc.price_ok_2" };
                        case QuickChat.OutOfStock: return new[] { "npc.out_of_stock" };
                        case QuickChat.ThankYou: return new[] { "npc.bye_1", "npc.bye_2" };
                        default: return new[] { "npc.chat_1", "npc.chat_2", "npc.chat_3", "npc.chat_4" };
                    }
            }
        }

        /// <summary>The emotion that goes with a pre-written line.</summary>
        public static Customers.CustomerEmotion EmotionFor(NpcEvent e, QuickChat quick)
        {
            switch (e)
            {
                case NpcEvent.Overpriced:
                case NpcEvent.ShortChange:
                case NpcEvent.ShortChangeAgain:
                case NpcEvent.GaveUpWaiting:
                case NpcEvent.NoRegister:
                case NpcEvent.Shoved:
                case NpcEvent.RobberyAttempt:
                case NpcEvent.Insulted:
                case NpcEvent.SlowService:
                    return Customers.CustomerEmotion.Angry;
                case NpcEvent.SlightlyExpensive:
                case NpcEvent.NotFound:
                case NpcEvent.SoldOut:
                case NpcEvent.EmptyStore:
                    return Customers.CustomerEmotion.Confused;
                case NpcEvent.TooMuchChange:
                    return Customers.CustomerEmotion.Laughing;
                case NpcEvent.Cheap:
                case NpcEvent.GoodService:
                case NpcEvent.Greeting:
                    return Customers.CustomerEmotion.Happy;
                case NpcEvent.MehService:
                    return Customers.CustomerEmotion.Neutral;
                default:
                    return quick == QuickChat.Hello || quick == QuickChat.ThankYou ? Customers.CustomerEmotion.Happy : Customers.CustomerEmotion.Neutral;
            }
        }

        /// <summary>The localized text of a quick-chat button (also what other players see).</summary>
        public static string QuickKey(QuickChat quick)
        {
            switch (quick)
            {
                case QuickChat.Hello: return "chat.q_hello";
                case QuickChat.NeedBag: return "chat.q_bag";
                case QuickChat.PriceTotal: return "chat.q_price";
                case QuickChat.OutOfStock: return "chat.q_out";
                case QuickChat.ThankYou: return "chat.q_thanks";
                case QuickChat.GetOut: return "chat.q_get_out";
                case QuickChat.Shove: return "chat.q_shove";
                case QuickChat.Rob: return "chat.q_rob";
                default: return string.Empty;
            }
        }

        /// <summary>The situation a quick action creates for the NPC.</summary>
        public static NpcEvent EventFor(QuickChat quick)
        {
            switch (quick)
            {
                case QuickChat.GetOut: return NpcEvent.Insulted;
                case QuickChat.Shove: return NpcEvent.Shoved;
                case QuickChat.Rob: return NpcEvent.RobberyAttempt;
                default: return NpcEvent.Chat;
            }
        }
    }
}
