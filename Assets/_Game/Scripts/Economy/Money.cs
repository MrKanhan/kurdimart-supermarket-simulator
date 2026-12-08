using System.Globalization;
using KurdiMart.Localization;

namespace KurdiMart.Economy
{
    /// <summary>Iraqi Dinar helpers. Prices move in steps of 250 IQD, the smallest banknote.</summary>
    public static class Money
    {
        public const long Step = 250;

        /// <summary>Banknotes the register can give as change.</summary>
        public static readonly long[] Banknotes = { 250, 500, 1000, 5000, 10000, 25000, 50000 };

        /// <summary>"12,500 IQD" in the current language (digits stay Western, as on Kurdish price tags).</summary>
        public static string Format(long amount) => Loc.Format("money.format", Number(amount));

        public static string Number(long amount) => amount.ToString("N0", CultureInfo.InvariantCulture);

        public static long RoundToStep(long amount) => (amount + Step / 2) / Step * Step;

        /// <summary>What a customer hands over for a bill: the next "round" amount a person would pay with.</summary>
        public static long CashPaidFor(long total, System.Random random)
        {
            long[] rounds = { 1000, 5000, 10000, 25000, 50000 };
            var options = new System.Collections.Generic.List<long>();
            foreach (var round in rounds)
            {
                var paid = (total + round - 1) / round * round;
                if (paid >= total && !options.Contains(paid))
                    options.Add(paid);
            }
            if (options.Count == 0)
                return total;
            // Usually the nearest round amount, sometimes a bigger note.
            var pick = random.NextDouble() < 0.65 ? 0 : random.Next(options.Count);
            return options[pick];
        }
    }
}
