using System;
using System.Collections.Generic;

namespace ETS2_ModTool
{
    public readonly record struct RealisticPriceCalculation(int Price, bool IsCuratedRoute);

    public static class RealisticFerryPricingService
    {
        private const double BasePortFee = 135.0;
        private const double RateUpTo12h = 0.42;
        private const double Rate12hTo24h = 0.30;
        private const double RateOver24h = 0.18;
        private const int MaxCapEuro = 980;

        private static readonly Dictionary<string, string> PortIdAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["patras_b"] = "patras",
            ["igoumenitsb"] = "igoumenitsa",
            ["chania_b"] = "chania",
            ["chios_b"] = "chios",
            ["mitilini_b"] = "mitilini",
            ["travemunde_p"] = "travemunde",
            ["rodbyhavn"] = "rodby",
            ["frederikshavn"] = "frederikshv",
            ["hoek"] = "hoek_van_holland",
            ["porto_vecchio"] = "porto_vec"
        };

        private static readonly Dictionary<string, int> CuratedRoutes = CreateCuratedRoutes();

        private static Dictionary<string, int> CreateCuratedRoutes()
        {
            var map = new Dictionary<string, int>(StringComparer.Ordinal);
            void Add(string a, string b, int price)
            {
                map[MakeBidirectionalKey(a, b)] = price;
            }

            // Ärmelkanal & Nordsee
            Add("calais", "dover", 340);
            Add("tunnel_c", "tunnel_d", 310);
            Add("dunkerque", "dover", 325);
            Add("europoort", "harwich", 440);
            Add("hoek_van_holland", "harwich", 440);
            Add("europoort", "hull", 510);
            Add("ijmuiden", "tyne", 590);
            Add("plymouth", "roscoff", 430);
            Add("plymouth", "santander", 680);
            Add("plymouth", "bilbao", 680);
            Add("esbjerg", "hull", 620);
            Add("esbjerg", "immingham", 620);

            // Vogelfluglinie, Kattegat & Skagerrak
            Add("puttgarden", "rodby", 275);
            Add("rostock", "gedser", 185);
            Add("rostock", "trelleborg", 460);
            Add("rostock", "malmo", 460);
            Add("travemunde", "trelleborg", 460);
            Add("travemunde", "malmo", 460);
            Add("frederikshv", "goteborg", 260);
            Add("frederikshv", "oslo", 450);
            Add("hirtshals", "kristiansand", 290);
            Add("hirtshals", "larvik", 310);
            Add("hirtshals", "stavanger", 520);
            Add("hirtshals", "bergen", 640);
            Add("kiel", "goteborg", 580);
            Add("kiel", "oslo", 660);

            // Ostsee & Baltikum
            Add("travemunde", "helsinki", 790);
            Add("travemunde", "liepaja", 690);
            Add("helsinki", "tallinn", 240);
            Add("gdynia", "karlskrona", 420);
            Add("gdansk", "nynashamn", 540);
            Add("nynashamn", "ventspils", 430);
            Add("kapellskar", "naantali", 360);
            Add("kapellskar", "paldiski", 390);
            Add("umea", "vaasa", 320);

            // Mittelmeer & Adria
            Add("messina", "giovanni", 135);
            Add("bari", "durres", 380);
            Add("ancona", "split", 440);
            Add("ancona", "durres", 540);
            Add("bari", "igoumenitsa", 480);
            Add("bari", "patras", 590);
            Add("ancona", "igoumenitsa", 640);
            Add("ancona", "patras", 740);
            Add("trieste", "igoumenitsa", 780);
            Add("trieste", "patras", 860);
            Add("napoli", "palermo", 460);
            Add("cagliari", "palermo", 470);
            Add("napoli", "cagliari", 510);
            Add("barcelona", "marseille", 410);
            Add("barcelona", "portotorres", 520);
            Add("barcelona", "napoli", 720);
            Add("palermo", "valencia", 790);
            Add("marseille", "porto_vec", 490);
            Add("marseille", "ajaccio", 490);
            Add("piraeus", "heraklion", 440);
            Add("piraeus", "chania", 440);
            Add("piraeus", "rhodes", 590);

            return map;
        }

        public static RealisticPriceCalculation CalculateHgvPrice(FerryConnectionItem conn)
        {
            if (conn == null)
                return new RealisticPriceCalculation(0, IsCuratedRoute: false);

            return CalculateHgvPrice(
                conn.FromId,
                conn.ToId,
                conn.VanillaPrice,
                conn.VanillaTime,
                conn.VanillaDistance);
        }

        public static RealisticPriceCalculation CalculateHgvPrice(
            string? fromId,
            string? toId,
            int vanillaPrice,
            int vanillaTimeMinutes,
            int vanillaDistanceKm)
        {
            // Schutzregel 0: Kostenlose Mod-Verbindungen / Brücken-Connectoren unverändert lassen
            if (vanillaPrice <= 0)
                return new RealisticPriceCalculation(0, IsCuratedRoute: false);

            // Stufe 1: Kuratierte Routen-Referenz (16,5-m-HGV Speditionstarife)
            string normA = NormalizePortIdForLookup(fromId);
            string normB = NormalizePortIdForLookup(toId);
            if (!string.IsNullOrEmpty(normA) && !string.IsNullOrEmpty(normB))
            {
                string key = MakeBidirectionalKey(normA, normB);
                if (CuratedRoutes.TryGetValue(key, out int curatedPrice))
                    return new RealisticPriceCalculation(curatedPrice, IsCuratedRoute: true);
            }

            // Stufe 2a: Schutz für lokale Kurzstrecken-Fjord-/Flussfähren
            if (vanillaTimeMinutes <= 45 && vanillaDistanceKm <= 25)
            {
                if (vanillaPrice < 20)
                    return new RealisticPriceCalculation(vanillaPrice, IsCuratedRoute: false);

                double rawShort = 25.0 + Math.Max(0, vanillaTimeMinutes) * 1.15;
                double cappedShort = Math.Min(rawShort, vanillaPrice);
                int roundedShort = (int)(Math.Round(cappedShort / 5.0, MidpointRounding.AwayFromZero) * 5);
                if (roundedShort > vanillaPrice)
                    roundedShort = (vanillaPrice / 5) * 5;

                int finalShort = Math.Clamp(roundedShort, 20, vanillaPrice);
                return new RealisticPriceCalculation(finalShort, IsCuratedRoute: false);
            }

            // Stufe 2b: Reguläre Seefähren & Mod-Fähren (degressive Zeit-Formel)
            int t = Math.Max(1, vanillaTimeMinutes);
            double raw;
            if (t <= 720)
            {
                raw = BasePortFee + t * RateUpTo12h;
            }
            else if (t <= 1440)
            {
                raw = BasePortFee + (720 * RateUpTo12h) + ((t - 720) * Rate12hTo24h);
            }
            else
            {
                raw = BasePortFee + (720 * RateUpTo12h) + (720 * Rate12hTo24h) + ((t - 1440) * RateOver24h);
            }

            int rounded = (int)(Math.Round(raw / 5.0, MidpointRounding.AwayFromZero) * 5);
            int finalPrice = Math.Clamp(rounded, 135, MaxCapEuro);
            return new RealisticPriceCalculation(finalPrice, IsCuratedRoute: false);
        }

        private static string NormalizePortIdForLookup(string? id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return string.Empty;

            string norm = id.Trim().ToLowerInvariant();
            return PortIdAliases.TryGetValue(norm, out string? mapped) ? mapped : norm;
        }

        private static string MakeBidirectionalKey(string a, string b) =>
            string.CompareOrdinal(a, b) <= 0 ? $"{a}|{b}" : $"{b}|{a}";
    }
}
