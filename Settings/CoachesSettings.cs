using System;
using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ETS2_ModTool
{
    public class CoachesSettings
    {
        [Category("Coaches DLC (Bus Economy)")]
        [DisplayName("🚌 1. Busbetrieb: Linien, Fahrpläne & Haltestellen")]
        [Description("Haltestellen-Limits, Abfahrten pro Stadt, Zeitpuffer und Fährzeit-Anteile (bus_economy_data.sii). Hinweis: ETS2 1.62 definiert in bus_economy_data.sii keine eigenen €/km-Basiswerte – Bus-Vergütungen werden über die Bus-Skill-Umsatzboni (Blöcke 4–9) und Zufriedenheits-Stufen gesteuert.")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public CoachesRouteSettings Routes { get; set; } = new CoachesRouteSettings();

        [Category("Coaches DLC (Bus Economy)")]
        [DisplayName("🚌 2. Busbetrieb: Fahrgast-Zufriedenheit, G-Kräfte & Strafen")]
        [Description("G-Kraft-Grenzwerte, Geschwindigkeits-/Unfall-/Verspätungsstrafen, Verschleiß-Toleranz und Positiv-Boni für Fahrgäste (bus_economy_data.sii).")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public CoachesSatisfactionSettings Satisfaction { get; set; } = new CoachesSatisfactionSettings();

        [Category("Coaches DLC (Bus Economy)")]
        [DisplayName("🚌 3. Busbetrieb: Bus-Level & Erfahrungspunkte (XP-Kurve)")]
        [Description("Skaliert die benötigten Erfahrungspunkte für alle 30 Bus-Karriere-Level in bus_economy_data_xp.sii.")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public CoachesXpSettings LevelXp { get; set; } = new CoachesXpSettings();

        [Category("Coaches DLC (Bus Economy)")]
        [DisplayName("🚌 4. Bus-Skill: Lange Schicht (Long Duty)")]
        [Description("Schaltet Buslinien mit mehr Haltestellen frei und erhöht XP sowie Ticketeinnahmen (3 Ränge, skill_data.sii).")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusLongDutySkillSettings BusLongDuty { get; set; } = new BusLongDutySkillSettings();

        [Category("Coaches DLC (Bus Economy)")]
        [DisplayName("🚌 5. Bus-Skill: Straffer Fahrplan (Tight Schedule)")]
        [Description("Schaltet anspruchsvollere Busfahrpläne mit kürzeren Fahrzeiten und höherem XP-Bonus frei (3 Ränge, skill_data.sii).")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusTightScheduleSkillSettings BusTightSchedule { get; set; } = new BusTightScheduleSkillSettings();

        [Category("Coaches DLC (Bus Economy)")]
        [DisplayName("🚌 6. Bus-Skill: Fahrgast-Toleranz (Satisfaction Decrease)")]
        [Description("Verringert den Zufriedenheitsverlust der Fahrgäste bei Fahrfehlern und erhöht den Ticketumsatz (3 Ränge, skill_data.sii).")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusSatisfactionDecreaseSkillSettings BusSatisfactionDecrease { get; set; } = new BusSatisfactionDecreaseSkillSettings();

        [Category("Coaches DLC (Bus Economy)")]
        [DisplayName("🚌 7. Bus-Skill: Sanfte Fahrweise (Low Acceleration)")]
        [Description("Senkt die Empfindlichkeit der Fahrgäste gegenüber starkem Bremsen/Beschleunigen und gewährt XP- & Umsatzboni (3 Ränge, skill_data.sii).")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusLowAccelerationSkillSettings BusLowAcceleration { get; set; } = new BusLowAccelerationSkillSettings();

        [Category("Coaches DLC (Bus Economy)")]
        [DisplayName("🚌 8. Bus-Skill: Fahrgast-Begeisterung (Satisfaction Increase)")]
        [Description("Verstärkt den positiven Zufriedenheitsgewinn der Passagiere während einer angenehmen Busfahrt (3 Ränge, skill_data.sii).")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusSatisfactionIncreaseSkillSettings BusSatisfactionIncrease { get; set; } = new BusSatisfactionIncreaseSkillSettings();

        [Category("Coaches DLC (Bus Economy)")]
        [DisplayName("🚌 9. Bus-Skill: Sparsame Bus-Fahrweise (Bus Eco Driving)")]
        [Description("Senkt den Treibstoffverbrauch beim Fahren von Reisebussen je freigeschaltetem Rang (3 Ränge, skill_data.sii).")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusEcoDrivingSkillSettings BusEcoDriving { get; set; } = new BusEcoDrivingSkillSettings();

        private static readonly int[] VanillaBusLevelXp =
        {
            200, 500, 700, 900, 1000, 1100, 1300, 1600, 1700, 2100,
            2300, 2600, 2700, 2900, 3000, 3100, 3400, 3700, 4000, 4300,
            4600, 4700, 4900, 5200, 5700, 5900, 6000, 6200, 6600, 6800
        };

        private static readonly Regex ValidSiiNumberRegex = new Regex(@"^-?\d+(\.\d+)?([eE][+-]?\d+)?$", RegexOptions.Compiled);

        private static string? NormalizeNumericValue(string? val)
        {
            if (string.IsNullOrWhiteSpace(val)) return null;
            string normalized = val.Trim().Replace(',', '.');
            return ValidSiiNumberRegex.IsMatch(normalized) ? normalized : null;
        }

        public void ImportBusEconomy(string content)
        {
            // 1. Routes & Timetables
            Routes.StopsPerRouteMax = ExtractValue(content, "stops_per_route_max", Routes.StopsPerRouteMax);
            Routes.DeparturesPerCityMin = ExtractValue(content, "departures_per_city_min", Routes.DeparturesPerCityMin);
            Routes.DeparturesPerCityMax = ExtractValue(content, "departures_per_city_max", Routes.DeparturesPerCityMax);
            Routes.TouristDeparturesPerCityMin = ExtractValue(content, "tourist_departures_per_city_min", Routes.TouristDeparturesPerCityMin);
            Routes.TouristDeparturesPerCityMax = ExtractValue(content, "tourist_departures_per_city_max", Routes.TouristDeparturesPerCityMax);
            Routes.OfferTimeFactor = ExtractValue(content, "offer_time_factor", Routes.OfferTimeFactor);
            Routes.OfferAdditionalTimeStageM = ExtractValue(content, "offer_additional_time_stage_m", Routes.OfferAdditionalTimeStageM);
            Routes.TouristOfferTimeFactor = ExtractValue(content, "tourist_offer_time_factor", Routes.TouristOfferTimeFactor);
            Routes.TouristOfferAdditionalTimeStageM = ExtractValue(content, "tourist_offer_additional_time_stage_m", Routes.TouristOfferAdditionalTimeStageM);
            Routes.MaxFerryTimePercentage = ExtractValue(content, "max_ferry_time_percentage", Routes.MaxFerryTimePercentage);
            Routes.TouristMaxFerryTimePercentage = ExtractValue(content, "tourist_max_ferry_time_percentage", Routes.TouristMaxFerryTimePercentage);
            Routes.TouristStopDistanceMinKm = ExtractValue(content, "tourist_stop_distance_min_km", Routes.TouristStopDistanceMinKm);
            Routes.TouristStopLocalDistanceMaxKm = ExtractValue(content, "tourist_stop_local_distance_max_km", Routes.TouristStopLocalDistanceMaxKm);
            Routes.TouristStopGlobalDistanceMaxKm = ExtractValue(content, "tourist_stop_global_distance_max_km", Routes.TouristStopGlobalDistanceMaxKm);
            Routes.RouteDirDiff = ExtractValue(content, "route_dir_diff", Routes.RouteDirDiff);

            // 2. Satisfaction, G-Forces & Penalties
            (Satisfaction.NewPassengerMin, Satisfaction.NewPassengerMax) =
                ExtractTuple2(content, "satisfaction_new_passenger", Satisfaction.NewPassengerMin, Satisfaction.NewPassengerMax);
            Satisfaction.PenaltyCooldownTimeS = ExtractValue(content, "satisfaction_penalty_cooldown_time_s", Satisfaction.PenaltyCooldownTimeS);

            (Satisfaction.AccelLimitNormalLateral, Satisfaction.AccelLimitNormalVertical, Satisfaction.AccelLimitNormalLongitudinal) =
                ExtractSequentialTuple3(content, "satisfaction_acceleration_limits", 0,
                    Satisfaction.AccelLimitNormalLateral, Satisfaction.AccelLimitNormalVertical, Satisfaction.AccelLimitNormalLongitudinal);

            (Satisfaction.AccelPenaltyNormalMin, Satisfaction.AccelPenaltyNormalMax) =
                ExtractSequentialTuple2(content, "satisfaction_acceleration_penalties", 0,
                    Satisfaction.AccelPenaltyNormalMin, Satisfaction.AccelPenaltyNormalMax);

            Satisfaction.AccelProbNormal = ExtractSequentialScalar(content, "satisfaction_acceleration_probabilities", 0, Satisfaction.AccelProbNormal);

            (_, _, Satisfaction.AccelLimitSevereLongitudinal) =
                ExtractSequentialTuple3(content, "satisfaction_acceleration_limits", 1,
                    "1000.0", "1000.0", Satisfaction.AccelLimitSevereLongitudinal);

            (Satisfaction.AccelPenaltySevereMin, Satisfaction.AccelPenaltySevereMax) =
                ExtractSequentialTuple2(content, "satisfaction_acceleration_penalties", 1,
                    Satisfaction.AccelPenaltySevereMin, Satisfaction.AccelPenaltySevereMax);

            // Exact SCS typo in ETS2 1.62: satisfaction_accelaration_capture_time_s
            Satisfaction.AccelCaptureTimeS = ExtractValue(content, "satisfaction_accelaration_capture_time_s", Satisfaction.AccelCaptureTimeS);

            (_, _, Satisfaction.FailureAccelLimitLongitudinal) =
                ExtractTuple3(content, "failure_acceleration_limit", "-1.0", "-1.0", Satisfaction.FailureAccelLimitLongitudinal);

            Satisfaction.CrashLimitKph = ExtractSequentialScalar(content, "satisfaction_crash_limits_kph", 0, Satisfaction.CrashLimitKph);
            (Satisfaction.CrashPenaltyMin, Satisfaction.CrashPenaltyMax) =
                ExtractSequentialTuple2(content, "satisfaction_crash_penalties", 0, Satisfaction.CrashPenaltyMin, Satisfaction.CrashPenaltyMax);

            Satisfaction.SpeedTriggerKph = ExtractValue(content, "satisfaction_speed_trigger_kph", Satisfaction.SpeedTriggerKph);
            Satisfaction.SpeedTriggerTimeS = ExtractValue(content, "satisfaction_speed_trigger_time_s", Satisfaction.SpeedTriggerTimeS);
            (Satisfaction.SpeedPenaltyMin, Satisfaction.SpeedPenaltyMax) =
                ExtractTuple2(content, "satisfaction_speed_penalty", Satisfaction.SpeedPenaltyMin, Satisfaction.SpeedPenaltyMax);

            Satisfaction.LateTimeMinutes = ExtractValue(content, "satisfaction_late_time_m", Satisfaction.LateTimeMinutes);
            (Satisfaction.LatePenaltyMin, Satisfaction.LatePenaltyMax) =
                ExtractTuple2(content, "satisfaction_late_penalty", Satisfaction.LatePenaltyMin, Satisfaction.LatePenaltyMax);

            (Satisfaction.OffencePenaltyMin, Satisfaction.OffencePenaltyMax) =
                ExtractTuple2(content, "satisfaction_offence_penalty", Satisfaction.OffencePenaltyMin, Satisfaction.OffencePenaltyMax);

            Satisfaction.CoreWearLimitNewPassenger = ExtractValue(content, "satisfaction_new_passenger_core_wear_limit", Satisfaction.CoreWearLimitNewPassenger);
            Satisfaction.NoPenaltyRewardDistanceKm = ExtractValue(content, "satisfaction_no_penalty_reward_distance_km", Satisfaction.NoPenaltyRewardDistanceKm);
            (Satisfaction.NoPenaltyRewardMin, Satisfaction.NoPenaltyRewardMax) =
                ExtractTuple2(content, "satisfaction_no_penalty_reward", Satisfaction.NoPenaltyRewardMin, Satisfaction.NoPenaltyRewardMax);
            (Satisfaction.NoPenaltyStageRewardMin, Satisfaction.NoPenaltyStageRewardMax) =
                ExtractTuple2(content, "satisfaction_no_penalty_stage_reward", Satisfaction.NoPenaltyStageRewardMin, Satisfaction.NoPenaltyStageRewardMax);
            (Satisfaction.OnTimeRewardMin, Satisfaction.OnTimeRewardMax) =
                ExtractTuple2(content, "satisfaction_on_time_reward", Satisfaction.OnTimeRewardMin, Satisfaction.OnTimeRewardMax);
        }

        public void ExportBusEconomy(ref string content)
        {
            // Clamp stops_per_route_max to >= 2 ("so must be at least 2")
            string? safeStops = NormalizeNumericValue(Routes.StopsPerRouteMax);
            if (safeStops != null && double.TryParse(safeStops, NumberStyles.Float, CultureInfo.InvariantCulture, out double stopsVal))
            {
                int clampedStops = Math.Max(2, (int)Math.Round(stopsVal));
                UpdateParameter(ref content, "stops_per_route_max", clampedStops.ToString(CultureInfo.InvariantCulture));
            }

            UpdateParameter(ref content, "departures_per_city_min", Routes.DeparturesPerCityMin);
            UpdateParameter(ref content, "departures_per_city_max", Routes.DeparturesPerCityMax);
            UpdateParameter(ref content, "tourist_departures_per_city_min", Routes.TouristDeparturesPerCityMin);
            UpdateParameter(ref content, "tourist_departures_per_city_max", Routes.TouristDeparturesPerCityMax);
            UpdateParameter(ref content, "offer_time_factor", Routes.OfferTimeFactor);
            UpdateParameter(ref content, "offer_additional_time_stage_m", Routes.OfferAdditionalTimeStageM);
            UpdateParameter(ref content, "tourist_offer_time_factor", Routes.TouristOfferTimeFactor);
            UpdateParameter(ref content, "tourist_offer_additional_time_stage_m", Routes.TouristOfferAdditionalTimeStageM);
            UpdateParameter(ref content, "max_ferry_time_percentage", Routes.MaxFerryTimePercentage);
            UpdateParameter(ref content, "tourist_max_ferry_time_percentage", Routes.TouristMaxFerryTimePercentage);
            UpdateParameter(ref content, "tourist_stop_distance_min_km", Routes.TouristStopDistanceMinKm);
            UpdateParameter(ref content, "tourist_stop_local_distance_max_km", Routes.TouristStopLocalDistanceMaxKm);
            UpdateParameter(ref content, "tourist_stop_global_distance_max_km", Routes.TouristStopGlobalDistanceMaxKm);
            UpdateParameter(ref content, "route_dir_diff", Routes.RouteDirDiff);

            // 2. Satisfaction, G-Forces & Penalties
            UpdateTuple2(ref content, "satisfaction_new_passenger", Satisfaction.NewPassengerMin, Satisfaction.NewPassengerMax);
            UpdateParameter(ref content, "satisfaction_penalty_cooldown_time_s", Satisfaction.PenaltyCooldownTimeS);

            UpdateSequentialTuple3(ref content, "satisfaction_acceleration_limits", 0,
                Satisfaction.AccelLimitNormalLateral, Satisfaction.AccelLimitNormalVertical, Satisfaction.AccelLimitNormalLongitudinal);
            UpdateSequentialTuple2(ref content, "satisfaction_acceleration_penalties", 0,
                Satisfaction.AccelPenaltyNormalMin, Satisfaction.AccelPenaltyNormalMax);
            UpdateSequentialScalar(ref content, "satisfaction_acceleration_probabilities", 0, Satisfaction.AccelProbNormal);

            UpdateSequentialTuple3(ref content, "satisfaction_acceleration_limits", 1,
                "1000.0", "1000.0", Satisfaction.AccelLimitSevereLongitudinal);
            UpdateSequentialTuple2(ref content, "satisfaction_acceleration_penalties", 1,
                Satisfaction.AccelPenaltySevereMin, Satisfaction.AccelPenaltySevereMax);

            // Exact SCS typo in ETS2 1.62: satisfaction_accelaration_capture_time_s
            UpdateParameter(ref content, "satisfaction_accelaration_capture_time_s", Satisfaction.AccelCaptureTimeS);

            UpdateTuple3(ref content, "failure_acceleration_limit", "-1.0", "-1.0", Satisfaction.FailureAccelLimitLongitudinal);

            UpdateSequentialScalar(ref content, "satisfaction_crash_limits_kph", 0, Satisfaction.CrashLimitKph);
            UpdateSequentialTuple2(ref content, "satisfaction_crash_penalties", 0, Satisfaction.CrashPenaltyMin, Satisfaction.CrashPenaltyMax);

            UpdateParameter(ref content, "satisfaction_speed_trigger_kph", Satisfaction.SpeedTriggerKph);
            UpdateParameter(ref content, "satisfaction_speed_trigger_time_s", Satisfaction.SpeedTriggerTimeS);
            UpdateTuple2(ref content, "satisfaction_speed_penalty", Satisfaction.SpeedPenaltyMin, Satisfaction.SpeedPenaltyMax);

            UpdateParameter(ref content, "satisfaction_late_time_m", Satisfaction.LateTimeMinutes);
            UpdateTuple2(ref content, "satisfaction_late_penalty", Satisfaction.LatePenaltyMin, Satisfaction.LatePenaltyMax);

            UpdateTuple2(ref content, "satisfaction_offence_penalty", Satisfaction.OffencePenaltyMin, Satisfaction.OffencePenaltyMax);

            UpdateParameter(ref content, "satisfaction_new_passenger_core_wear_limit", Satisfaction.CoreWearLimitNewPassenger);
            UpdateParameter(ref content, "satisfaction_no_penalty_reward_distance_km", Satisfaction.NoPenaltyRewardDistanceKm);
            UpdateTuple2(ref content, "satisfaction_no_penalty_reward", Satisfaction.NoPenaltyRewardMin, Satisfaction.NoPenaltyRewardMax);
            UpdateTuple2(ref content, "satisfaction_no_penalty_stage_reward", Satisfaction.NoPenaltyStageRewardMin, Satisfaction.NoPenaltyStageRewardMax);
            UpdateTuple2(ref content, "satisfaction_on_time_reward", Satisfaction.OnTimeRewardMin, Satisfaction.OnTimeRewardMax);
        }

        public void ImportBusXp(string content)
        {
            MatchCollection matches = Regex.Matches(content, @"level_xp\[(\d+)\]:\s*(\d+)");
            if (matches.Count < 20) return;

            double sumImported = 0;
            double sumVanilla = 0;
            int matchedCount = 0;

            foreach (Match m in matches)
            {
                if (int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) &&
                    int.TryParse(m.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val) &&
                    idx >= 0 && idx < VanillaBusLevelXp.Length)
                {
                    sumImported += val;
                    sumVanilla += VanillaBusLevelXp[idx];
                    matchedCount++;
                }
            }

            if (matchedCount >= 20 && sumVanilla > 0)
            {
                double ratio = Math.Round(sumImported / sumVanilla, 2);
                LevelXp.LevelXpMultiplier = Math.Abs(ratio - Math.Round(ratio)) < 0.0001
                    ? ratio.ToString("0.0", CultureInfo.InvariantCulture)
                    : ratio.ToString("0.0#", CultureInfo.InvariantCulture);
            }
        }

        public void ExportBusXp(ref string content)
        {
            string? safeMult = NormalizeNumericValue(LevelXp.LevelXpMultiplier);
            double mult = 1.0;
            if (safeMult != null && double.TryParse(safeMult, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            {
                mult = parsed <= 0.05 ? 1.0 : Math.Clamp(parsed, 0.1, 10.0);
            }

            for (int i = 0; i < VanillaBusLevelXp.Length; i++)
            {
                int scaled = Math.Abs(mult - 1.0) < 0.0001
                    ? VanillaBusLevelXp[i]
                    : Math.Max(10, (int)(Math.Round(VanillaBusLevelXp[i] * mult / 10.0) * 10));

                content = Regex.Replace(content, $@"(level_xp\[{i}\]:\s*)[0-9]+", $"${{1}}{scaled}");
            }
        }

        public void ImportBusSkills(string content)
        {
            ImportBusRankArray(content, @"\.skills\.long_duty\.xp", "percentage_increase_per_rank", BusLongDuty.Xp);
            ImportBusRankArray(content, @"\.skills\.long_duty\.revenue", "percentage_increase_per_rank", BusLongDuty.Revenue);
            ImportBusRankArray(content, @"\.skills\.long_duty\.distances", "max_stops_per_rank", BusLongDuty.MaxStops);

            ImportBusRankArray(content, @"\.skills\.tight_sched\.xp", "percentage_increase_per_rank", BusTightSchedule.Xp);
            ImportBusRankArray(content, @"\.skills\.tight_sched\.less_time", "percentage_decrease_per_rank", BusTightSchedule.LessTime);

            ImportBusRankArray(content, @"\.skills\.sat_decrease\.revenue", "percentage_increase_per_rank", BusSatisfactionDecrease.Revenue);
            ImportBusRankArray(content, @"\.skills\.sat_decrease\.neg_satis", "percentage_increase_per_rank", BusSatisfactionDecrease.NegativeSatisfactionReduction);

            ImportBusRankArray(content, @"\.skills\.low_accel\.xp", "percentage_increase_per_rank", BusLowAcceleration.Xp);
            ImportBusRankArray(content, @"\.skills\.low_accel\.revenue", "percentage_increase_per_rank", BusLowAcceleration.Revenue);
            ImportBusRankArray(content, @"\.skills\.low_accel\.sensitivity", "percentage_decrease_per_rank", BusLowAcceleration.SensitivityDecrease);

            ImportBusRankArray(content, @"\.skills\.sat_increase\.pos_satis", "percentage_increase_per_rank", BusSatisfactionIncrease.PositiveSatisfactionIncrease);

            ImportBusRankArray(content, @"\.skills\.bus_eco\.saved", "percentage_decrease_per_rank", BusEcoDriving.Saved);
        }

        public void ExportBusSkills(ref string content)
        {
            ExportBusRankArray(ref content, @"\.skills\.long_duty\.xp", "percentage_increase_per_rank", BusLongDuty.Xp);
            ExportBusRankArray(ref content, @"\.skills\.long_duty\.revenue", "percentage_increase_per_rank", BusLongDuty.Revenue);
            ExportBusRankArray(ref content, @"\.skills\.long_duty\.distances", "max_stops_per_rank", BusLongDuty.MaxStops);

            ExportBusRankArray(ref content, @"\.skills\.tight_sched\.xp", "percentage_increase_per_rank", BusTightSchedule.Xp);
            ExportBusRankArray(ref content, @"\.skills\.tight_sched\.less_time", "percentage_decrease_per_rank", BusTightSchedule.LessTime);

            ExportBusRankArray(ref content, @"\.skills\.sat_decrease\.revenue", "percentage_increase_per_rank", BusSatisfactionDecrease.Revenue);
            ExportBusRankArray(ref content, @"\.skills\.sat_decrease\.neg_satis", "percentage_increase_per_rank", BusSatisfactionDecrease.NegativeSatisfactionReduction);

            ExportBusRankArray(ref content, @"\.skills\.low_accel\.xp", "percentage_increase_per_rank", BusLowAcceleration.Xp);
            ExportBusRankArray(ref content, @"\.skills\.low_accel\.revenue", "percentage_increase_per_rank", BusLowAcceleration.Revenue);
            ExportBusRankArray(ref content, @"\.skills\.low_accel\.sensitivity", "percentage_decrease_per_rank", BusLowAcceleration.SensitivityDecrease);

            ExportBusRankArray(ref content, @"\.skills\.sat_increase\.pos_satis", "percentage_increase_per_rank", BusSatisfactionIncrease.PositiveSatisfactionIncrease);

            ExportBusRankArray(ref content, @"\.skills\.bus_eco\.saved", "percentage_decrease_per_rank", BusEcoDriving.Saved);
        }

        // --- SII Scalar, Tuple & Sequential Array Helpers ---

        private static string ExtractValue(string content, string paramName, string fallback)
        {
            Match m = Regex.Match(content, $@"\b{paramName}:\s*(?<value>[0-9eE.+-]+)");
            return m.Success ? m.Groups["value"].Value : fallback;
        }

        private static void UpdateParameter(ref string content, string paramName, string val)
        {
            string? safeVal = NormalizeNumericValue(val);
            if (safeVal == null) return;
            content = Regex.Replace(content, $@"(\b{paramName}:\s*)[0-9eE.+-]+", $"${{1}}{safeVal}");
        }

        private static (string a, string b) ExtractTuple2(string content, string paramName, string fallbackA, string fallbackB)
        {
            Match m = Regex.Match(content, $@"\b{paramName}:\s*\(\s*(?<a>[0-9eE.+-]+)\s*,\s*(?<b>[0-9eE.+-]+)\s*\)");
            return m.Success ? (m.Groups["a"].Value, m.Groups["b"].Value) : (fallbackA, fallbackB);
        }

        private static void UpdateTuple2(ref string content, string paramName, string valA, string valB)
        {
            string? safeA = NormalizeNumericValue(valA);
            string? safeB = NormalizeNumericValue(valB);
            if (safeA == null || safeB == null) return;
            content = Regex.Replace(content,
                $@"(\b{paramName}:\s*)\(\s*[0-9eE.+-]+\s*,\s*[0-9eE.+-]+\s*\)",
                $"${{1}}({safeA}, {safeB})");
        }

        private static (string x, string y, string z) ExtractTuple3(string content, string paramName, string fx, string fy, string fz)
        {
            Match m = Regex.Match(content, $@"\b{paramName}:\s*\(\s*(?<x>[0-9eE.+-]+)\s*,\s*(?<y>[0-9eE.+-]+)\s*,\s*(?<z>[0-9eE.+-]+)\s*\)");
            return m.Success ? (m.Groups["x"].Value, m.Groups["y"].Value, m.Groups["z"].Value) : (fx, fy, fz);
        }

        private static void UpdateTuple3(ref string content, string paramName, string x, string y, string z)
        {
            string? safeX = NormalizeNumericValue(x);
            string? safeY = NormalizeNumericValue(y);
            string? safeZ = NormalizeNumericValue(z);
            if (safeX == null || safeY == null || safeZ == null) return;
            content = Regex.Replace(content,
                $@"(\b{paramName}:\s*)\(\s*[0-9eE.+-]+\s*,\s*[0-9eE.+-]+\s*,\s*[0-9eE.+-]+\s*\)",
                $"${{1}}({safeX}, {safeY}, {safeZ})");
        }

        private static (string a, string b) ExtractSequentialTuple2(string content, string arrayName, int index, string fallbackA, string fallbackB)
        {
            MatchCollection matches = Regex.Matches(content, $@"\b{arrayName}\[\]:\s*\(\s*(?<a>[0-9eE.+-]+)\s*,\s*(?<b>[0-9eE.+-]+)\s*\)");
            if (index >= 0 && index < matches.Count)
            {
                Match m = matches[index];
                return (m.Groups["a"].Value, m.Groups["b"].Value);
            }
            return (fallbackA, fallbackB);
        }

        private static void UpdateSequentialTuple2(ref string content, string arrayName, int index, string valA, string valB)
        {
            string? safeA = NormalizeNumericValue(valA);
            string? safeB = NormalizeNumericValue(valB);
            if (safeA == null || safeB == null) return;

            Regex r = new Regex($@"(\b{arrayName}\[\]:\s*)\(\s*[0-9eE.+-]+\s*,\s*[0-9eE.+-]+\s*\)");
            int currentIdx = 0;
            content = r.Replace(content, m =>
            {
                if (currentIdx++ == index)
                    return $"{m.Groups[1].Value}({safeA}, {safeB})";
                return m.Value;
            });
        }

        private static (string x, string y, string z) ExtractSequentialTuple3(string content, string arrayName, int index, string fx, string fy, string fz)
        {
            MatchCollection matches = Regex.Matches(content, $@"\b{arrayName}\[\]:\s*\(\s*(?<x>[0-9eE.+-]+)\s*,\s*(?<y>[0-9eE.+-]+)\s*,\s*(?<z>[0-9eE.+-]+)\s*\)");
            if (index >= 0 && index < matches.Count)
            {
                Match m = matches[index];
                return (m.Groups["x"].Value, m.Groups["y"].Value, m.Groups["z"].Value);
            }
            return (fx, fy, fz);
        }

        private static void UpdateSequentialTuple3(ref string content, string arrayName, int index, string x, string y, string z)
        {
            string? safeX = NormalizeNumericValue(x);
            string? safeY = NormalizeNumericValue(y);
            string? safeZ = NormalizeNumericValue(z);
            if (safeX == null || safeY == null || safeZ == null) return;

            Regex r = new Regex($@"(\b{arrayName}\[\]:\s*)\(\s*[0-9eE.+-]+\s*,\s*[0-9eE.+-]+\s*,\s*[0-9eE.+-]+\s*\)");
            int currentIdx = 0;
            content = r.Replace(content, m =>
            {
                if (currentIdx++ == index)
                    return $"{m.Groups[1].Value}({safeX}, {safeY}, {safeZ})";
                return m.Value;
            });
        }

        private static string ExtractSequentialScalar(string content, string arrayName, int index, string fallback)
        {
            MatchCollection matches = Regex.Matches(content, $@"\b{arrayName}\[\]:\s*(?<value>[0-9eE.+-]+)");
            if (index >= 0 && index < matches.Count)
            {
                return matches[index].Groups["value"].Value;
            }
            return fallback;
        }

        private static void UpdateSequentialScalar(ref string content, string arrayName, int index, string val)
        {
            string? safeVal = NormalizeNumericValue(val);
            if (safeVal == null) return;

            Regex r = new Regex($@"(\b{arrayName}\[\]:\s*)[0-9eE.+-]+");
            int currentIdx = 0;
            content = r.Replace(content, m =>
            {
                if (currentIdx++ == index)
                    return $"{m.Groups[1].Value}{safeVal}";
                return m.Value;
            });
        }

        private static void ImportBusRankArray(string content, string blockPattern, string propertyName, BusSkillRankValues target)
        {
            Match blockMatch = new Regex($@"{blockPattern}[^}}]*?\{{(?<inner>[^}}]+)\}}").Match(content);
            if (!blockMatch.Success) return;

            string blockBody = blockMatch.Groups["inner"].Value;
            MatchCollection matches = new Regex($@"{propertyName}\[\]:\s*(?<value>[0-9eE.-]+)").Matches(blockBody);

            if (matches.Count == 1)
            {
                string singleVal = matches[0].Groups["value"].Value;
                target.Rank1 = singleVal;
                target.Rank2 = singleVal;
                target.Rank3 = singleVal;
            }
            else if (matches.Count >= 3)
            {
                target.Rank1 = matches[0].Groups["value"].Value;
                target.Rank2 = matches[1].Groups["value"].Value;
                target.Rank3 = matches[2].Groups["value"].Value;
            }
        }

        private static void ExportBusRankArray(ref string content, string blockPattern, string propertyName, BusSkillRankValues values)
        {
            Regex blockRegex = new Regex($@"(?<header>{blockPattern}[^}}]*?\{{)(?<inner>[^}}]+)\}}");
            Match match = blockRegex.Match(content);
            if (!match.Success) return;

            string r1 = NormalizeNumericValue(values.Rank1) ?? "0.0";
            string r2 = NormalizeNumericValue(values.Rank2) ?? "0.0";
            string r3 = NormalizeNumericValue(values.Rank3) ?? "0.0";

            string header = match.Groups["header"].Value;
            string inner = match.Groups["inner"].Value;

            string cleaned = Regex.Replace(inner, $@"[ \t]*{propertyName}\[\]:[^\r\n]*(\r?\n)?", "");

            string newEntries =
                $"\n\t{propertyName}[]: {r1}" +
                $"\n\t{propertyName}[]: {r2}" +
                $"\n\t{propertyName}[]: {r3}\n";

            string replacement = header + cleaned.TrimEnd() + newEntries + "}";
            content = content.Substring(0, match.Index) + replacement + content.Substring(match.Index + match.Length);
        }
    }

    public class CoachesRouteSettings
    {
        [DisplayName("Max. Haltestellen pro Buslinie")]
        [Description("Standard: 10 (Min. 2) | Maximale Anzahl an Haltestellen einer generierten Buslinie inklusive Starthaltestelle.")]
        public string StopsPerRouteMax { get; set; } = "10";

        [DisplayName("Abfahrten pro Stadt (Min.)")]
        [Description("Standard: 4 | Minimale Anzahl regulärer Buslinien-Angebote, die pro Stadt generiert werden.")]
        public string DeparturesPerCityMin { get; set; } = "4";

        [DisplayName("Abfahrten pro Stadt (Max.)")]
        [Description("Standard: 8 | Maximale Anzahl regulärer Buslinien-Angebote, die pro Stadt generiert werden.")]
        public string DeparturesPerCityMax { get; set; } = "8";

        [DisplayName("Touristik-Abfahrten pro Stadt (Min.)")]
        [Description("Standard: 4 | Minimale Anzahl touristischer Busaufträge, die pro Stadt generiert werden.")]
        public string TouristDeparturesPerCityMin { get; set; } = "4";

        [DisplayName("Touristik-Abfahrten pro Stadt (Max.)")]
        [Description("Standard: 8 | Maximale Anzahl touristischer Busaufträge, die pro Stadt generiert werden.")]
        public string TouristDeparturesPerCityMax { get; set; } = "8";

        [DisplayName("Fahrplan-Zeitfaktor (Linie)")]
        [Description("Standard: 1.0 | Multipliziert die geschätzte Fahrzeit regulärer Buslinien (höher = entspanntere Fahrpläne, niedriger = straffer).")]
        public string OfferTimeFactor { get; set; } = "1.0";

        [DisplayName("Zusatzzeit pro Etappe (Min.)")]
        [Description("Standard: 15 | Zusätzliche Pufferzeit in Spielminuten pro Haltestellen-Etappe bei regulären Linien.")]
        public string OfferAdditionalTimeStageM { get; set; } = "15";

        [DisplayName("Fahrplan-Zeitfaktor (Touristik)")]
        [Description("Standard: 1.3 | Multipliziert die geschätzte Fahrzeit bei Touristik-Busfahrten.")]
        public string TouristOfferTimeFactor { get; set; } = "1.3";

        [DisplayName("Touristik-Zusatzzeit pro Etappe (Min.)")]
        [Description("Standard: 15 | Zusätzliche Pufferzeit in Spielminuten pro Etappe bei Touristik-Busfahrten.")]
        public string TouristOfferAdditionalTimeStageM { get; set; } = "15";

        [DisplayName("Max. Fährzeit-Anteil Linie (%)")]
        [Description("Standard: 55 | Buslinien mit höherem Fährzeit-Anteil an der Gesamtzeit werden bei der Generierung verworfen.")]
        public string MaxFerryTimePercentage { get; set; } = "55";

        [DisplayName("Max. Fährzeit-Anteil Touristik (%)")]
        [Description("Standard: 85 | Touristik-Busrouten mit höherem Fährzeit-Anteil werden bei der Generierung verworfen.")]
        public string TouristMaxFerryTimePercentage { get; set; } = "85";

        [DisplayName("Touristik-Stopp Mindestabstand (km)")]
        [Description("Standard: 20 | Mindestdistanz zwischen zwei aufeinanderfolgenden Touristik-Haltestellen in Kilometern.")]
        public string TouristStopDistanceMinKm { get; set; } = "20";

        [DisplayName("Touristik-Stopp Lokal-Max (km)")]
        [Description("Standard: 400 | Maximale Entfernung lokaler Touristik-Ziele vom Ausgangsort in Kilometern.")]
        public string TouristStopLocalDistanceMaxKm { get; set; } = "400";

        [DisplayName("Touristik-Stopp Global-Max (km)")]
        [Description("Standard: 1000 | Maximale Entfernung globaler Touristik-Ziele (z. B. bekannte Sehenswürdigkeiten) in Kilometern.")]
        public string TouristStopGlobalDistanceMaxKm { get; set; } = "1000";

        [DisplayName("Max. Richtungsabweichung (°)")]
        [Description("Standard: 65.0 | Maximaler Winkelunterschied zwischen zwei aufeinanderfolgenden Routensegmenten bei der Liniengenerierung.")]
        public string RouteDirDiff { get; set; } = "65.0";
    }

    public class CoachesSatisfactionSettings
    {
        [DisplayName("Start-Zufriedenheit neuer Fahrgäste (Min.)")]
        [Description("Standard: 0.45 | Untere Grenze der Startzufriedenheit beim Einsteigen neuer Fahrgäste.")]
        public string NewPassengerMin { get; set; } = "0.45";

        [DisplayName("Start-Zufriedenheit neuer Fahrgäste (Max.)")]
        [Description("Standard: 0.8 | Obere Grenze der Startzufriedenheit beim Einsteigen neuer Fahrgäste.")]
        public string NewPassengerMax { get; set; } = "0.8";

        [DisplayName("Abklingzeit zwischen Strafen (Sek.)")]
        [Description("Standard: 5 | Sperrzeit in Sekunden nach einem Zufriedenheitsabzug, bevor die nächste Strafe ausgelöst werden kann.")]
        public string PenaltyCooldownTimeS { get; set; } = "5";

        [DisplayName("G-Kraft-Limit Normal: Seitlich (m/s²)")]
        [Description("Standard: 6.0 | Seitliche Querbeschleunigung (Kurvenfahrt), ab der ein normaler Komfort-Abzug ausgelöst wird.")]
        public string AccelLimitNormalLateral { get; set; } = "6.0";

        [DisplayName("G-Kraft-Limit Normal: Vertikal (m/s²)")]
        [Description("Standard: 6.0 | Vertikale Beschleunigung (Bodenwellen/Schlaglöcher), ab der ein normaler Komfort-Abzug ausgelöst wird.")]
        public string AccelLimitNormalVertical { get; set; } = "6.0";

        [DisplayName("G-Kraft-Limit Normal: Längs (m/s²)")]
        [Description("Standard: 6.0 | Längsbeschleunigung (Bremsen/Gasgeben), ab der ein normaler Komfort-Abzug ausgelöst wird.")]
        public string AccelLimitNormalLongitudinal { get; set; } = "6.0";

        [DisplayName("G-Kraft-Strafe Normal (Min.)")]
        [Description("Standard: 0.09 | Minimaler Zufriedenheitsabzug bei Überschreitung der normalen G-Kraft-Limits.")]
        public string AccelPenaltyNormalMin { get; set; } = "0.09";

        [DisplayName("G-Kraft-Strafe Normal (Max.)")]
        [Description("Standard: 0.18 | Maximaler Zufriedenheitsabzug bei Überschreitung der normalen G-Kraft-Limits.")]
        public string AccelPenaltyNormalMax { get; set; } = "0.18";

        [DisplayName("G-Kraft-Strafe Wahrscheinlichkeit (Normal)")]
        [Description("Standard: 1.0 (100%) | Wahrscheinlichkeit (0.0 bis 1.0), dass eine normale G-Kraft-Überschreitung bestraft wird.")]
        public string AccelProbNormal { get; set; } = "1.0";

        [DisplayName("G-Kraft-Limit Stark: Längs (m/s²)")]
        [Description("Standard: 11.0 | Harte Längsbeschleunigung (Vollbremsung/Aufprall), ab der eine schwere Komfort-Strafe greift.")]
        public string AccelLimitSevereLongitudinal { get; set; } = "11.0";

        [DisplayName("G-Kraft-Strafe Stark (Min.)")]
        [Description("Standard: 0.6 | Minimaler Zufriedenheitsabzug bei starker Beschleunigung/Vollbremsung.")]
        public string AccelPenaltySevereMin { get; set; } = "0.6";

        [DisplayName("G-Kraft-Strafe Stark (Max.)")]
        [Description("Standard: 0.9 | Maximaler Zufriedenheitsabzug bei starker Beschleunigung/Vollbremsung.")]
        public string AccelPenaltySevereMax { get; set; } = "0.9";

        [DisplayName("G-Kraft-Erfassungsfenster (Sek.)")]
        [Description("Standard: 3 | Zeitfenster in Sekunden für die Erfassung von Beschleunigungsspitzen (satisfaction_accelaration_capture_time_s).")]
        public string AccelCaptureTimeS { get; set; } = "3";

        [DisplayName("Abbruch-G-Kraft-Limit: Längs (m/s²)")]
        [Description("Standard: 22.0 | Kritische Längsbeschleunigung (Unfall), bei der die Busfahrt sofort als fehlgeschlagen gilt.")]
        public string FailureAccelLimitLongitudinal { get; set; } = "22.0";

        [DisplayName("Unfall-Tempo-Limit (km/h)")]
        [Description("Standard: 6.0 | Aufprallgeschwindigkeit in km/h, ab der eine Kollision als Unfall-Strafe gewertet wird.")]
        public string CrashLimitKph { get; set; } = "6.0";

        [DisplayName("Unfall-Strafe (Min.)")]
        [Description("Standard: 0.05 | Minimaler Zufriedenheitsabzug bei einer Kollision.")]
        public string CrashPenaltyMin { get; set; } = "0.05";

        [DisplayName("Unfall-Strafe (Max.)")]
        [Description("Standard: 0.1 | Maximaler Zufriedenheitsabzug bei einer Kollision.")]
        public string CrashPenaltyMax { get; set; } = "0.1";

        [DisplayName("Raser-Tempo-Schwelle (km/h)")]
        [Description("Standard: 130.0 | Geschwindigkeit in km/h, ab der Fahrgäste wegen Raserei unruhig werden.")]
        public string SpeedTriggerKph { get; set; } = "130.0";

        [DisplayName("Raser-Dauer bis Strafe (Sek.)")]
        [Description("Standard: 5 | Dauer in Sekunden über der Tempo-Schwelle, bis ein Zufriedenheitsabzug erfolgt.")]
        public string SpeedTriggerTimeS { get; set; } = "5";

        [DisplayName("Tempo-Strafe (Min.)")]
        [Description("Standard: 0.09 | Minimaler Zufriedenheitsabzug bei zu hoher Geschwindigkeit.")]
        public string SpeedPenaltyMin { get; set; } = "0.09";

        [DisplayName("Tempo-Strafe (Max.)")]
        [Description("Standard: 0.18 | Maximaler Zufriedenheitsabzug bei zu hoher Geschwindigkeit.")]
        public string SpeedPenaltyMax { get; set; } = "0.18";

        [DisplayName("Verspätungs-Toleranz (Min.)")]
        [Description("Standard: 15 | Verspätung in Spielminuten, ab der Fahrgäste unzufrieden werden.")]
        public string LateTimeMinutes { get; set; } = "15";

        [DisplayName("Verspätungs-Strafe (Min.)")]
        [Description("Standard: 0.05 | Minimaler Zufriedenheitsabzug bei verspäteter Ankunft.")]
        public string LatePenaltyMin { get; set; } = "0.05";

        [DisplayName("Verspätungs-Strafe (Max.)")]
        [Description("Standard: 0.13 | Maximaler Zufriedenheitsabzug bei verspäteter Ankunft.")]
        public string LatePenaltyMax { get; set; } = "0.13";

        [DisplayName("Verkehrsverstoß-Strafe (Min.)")]
        [Description("Standard: 0.10 | Minimaler Zufriedenheitsabzug bei einem Verkehrsverstoß (z. B. Rotlicht, Blitzer).")]
        public string OffencePenaltyMin { get; set; } = "0.10";

        [DisplayName("Verkehrsverstoß-Strafe (Max.)")]
        [Description("Standard: 0.20 | Maximaler Zufriedenheitsabzug bei einem Verkehrsverstoß.")]
        public string OffencePenaltyMax { get; set; } = "0.20";

        [DisplayName("Verschleiß-Limit für neue Fahrgäste")]
        [Description("Standard: 0.2 (20%) | Maximaler Bus-Verschleiß, bis zu dem neue Fahrgäste ohne Abzug zufrieden bleiben.")]
        public string CoreWearLimitNewPassenger { get; set; } = "0.2";

        [DisplayName("Bonus-Distanz ohne Strafe (km)")]
        [Description("Standard: 30 | Strecke in km ohne Strafereignis, nach der Fahrgäste Zufriedenheit hinzugewinnen.")]
        public string NoPenaltyRewardDistanceKm { get; set; } = "30";

        [DisplayName("Komfort-Bonus ohne Strafe (Min.)")]
        [Description("Standard: 0.06 | Minimaler Zufriedenheitsgewinn nach fehlerfreier Fahrtstrecke.")]
        public string NoPenaltyRewardMin { get; set; } = "0.06";

        [DisplayName("Komfort-Bonus ohne Strafe (Max.)")]
        [Description("Standard: 0.12 | Maximaler Zufriedenheitsgewinn nach fehlerfreier Fahrtstrecke.")]
        public string NoPenaltyRewardMax { get; set; } = "0.12";

        [DisplayName("Etappen-Bonus ohne Strafe (Min.)")]
        [Description("Standard: 0.06 | Minimaler Zufriedenheitsgewinn bei fehlerfreier Zwischenetappe.")]
        public string NoPenaltyStageRewardMin { get; set; } = "0.06";

        [DisplayName("Etappen-Bonus ohne Strafe (Max.)")]
        [Description("Standard: 0.12 | Maximaler Zufriedenheitsgewinn bei fehlerfreier Zwischenetappe.")]
        public string NoPenaltyStageRewardMax { get; set; } = "0.12";

        [DisplayName("Pünktlichkeits-Bonus (Min.)")]
        [Description("Standard: 0.06 | Minimaler Zufriedenheitsgewinn bei pünktlicher Ankunft am Haltepunkt.")]
        public string OnTimeRewardMin { get; set; } = "0.06";

        [DisplayName("Pünktlichkeits-Bonus (Max.)")]
        [Description("Standard: 0.18 | Maximaler Zufriedenheitsgewinn bei pünktlicher Ankunft am Haltepunkt.")]
        public string OnTimeRewardMax { get; set; } = "0.18";
    }

    public class CoachesXpSettings
    {
        [DisplayName("Bus-Level XP-Grenzen Multiplikator")]
        [Description("Standard: 1.0 (Vanilla: 200–6.800 XP je Level) | Skaliert die benötigten XP für alle 30 Bus-Level.\n• Beispiel: 0.5 = halbierte XP-Grenzen (2× schnellerer Bus-Levelaufstieg) | 1.5–2.0 = langsamerer Hardcore-Fortschritt.")]
        public string LevelXpMultiplier { get; set; } = "1.0";
    }

    // --- 3-rank value class for ETS2 1.62+ Bus skills (skill_data.sii) ---
    public class BusSkillRankValues
    {
        [DisplayName("Rang 1")]
        public string Rank1 { get; set; } = "0.0";

        [DisplayName("Rang 2")]
        public string Rank2 { get; set; } = "0.0";

        [DisplayName("Rang 3")]
        public string Rank3 { get; set; } = "0.0";

        public BusSkillRankValues()
        {
        }

        public BusSkillRankValues(string r1, string r2, string r3)
        {
            Rank1 = r1;
            Rank2 = r2;
            Rank3 = r3;
        }
    }

    public class BusLongDutySkillSettings
    {
        [DisplayName("XP-Bonus je Rang")]
        [Description("Standard: 0.05 bis 0.15 (+5% bis +15%) | Zusätzlicher XP-Bonus für lange Buslinien mit mehreren Zwischenstopps auf Rang 1 bis 3.")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusSkillRankValues Xp { get; set; } = new BusSkillRankValues("0.05", "0.10", "0.15");

        [DisplayName("Umsatz-Bonus (Revenue) je Rang")]
        [Description("Standard: 0.05 bis 0.15 (+5% bis +15%) | Zusätzlicher Einnahmen-Bonus für lange Buslinien je freigeschaltetem Rang.")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusSkillRankValues Revenue { get; set; } = new BusSkillRankValues("0.05", "0.10", "0.15");

        [DisplayName("Max. Haltestellen pro Linie je Rang")]
        [Description("Standard: 4, 6, 8 Stopps | Maximale Anzahl an Haltestellen einer Buslinie, die auf dem jeweiligen Rang freigeschaltet wird.")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusSkillRankValues MaxStops { get; set; } = new BusSkillRankValues("4", "6", "8");
    }

    public class BusTightScheduleSkillSettings
    {
        [DisplayName("XP-Bonus je Rang")]
        [Description("Standard: 0.10, 0.20, 0.40 (+10% bis +40%) | Zusätzlicher XP-Bonus für das Einhalten besonders straffer Busfahrpläne.")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusSkillRankValues Xp { get; set; } = new BusSkillRankValues("0.1", "0.2", "0.4");

        [DisplayName("Fahrzeit-Verkürzung je Rang")]
        [Description("Standard: 0.05, 0.10, 0.15 (-5% bis -15%) | Um welchen Prozentsatz das vorgegebene Zeitfenster des Fahrplans je Rang knapper bemessen ist.")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusSkillRankValues LessTime { get; set; } = new BusSkillRankValues("0.05", "0.1", "0.15");
    }

    public class BusSatisfactionDecreaseSkillSettings
    {
        [DisplayName("Umsatz-Bonus (Revenue) je Rang")]
        [Description("Standard: 0.10, 0.20, 0.30 (+10% bis +30%) | Zusätzlicher Einnahmen-Bonus für Busfahrten mit anspruchsvollen Passagieren.")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusSkillRankValues Revenue { get; set; } = new BusSkillRankValues("0.1", "0.2", "0.3");

        [DisplayName("Reduzierung von Unzufriedenheit je Rang")]
        [Description("Standard: 0.20, 0.40, 0.60 (-20% bis -60%) | Dämpft den Abzug bei der Fahrgastzufriedenheit (z. B. bei Verspätungen oder kleineren Fehlern).")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusSkillRankValues NegativeSatisfactionReduction { get; set; } = new BusSkillRankValues("0.2", "0.4", "0.6");
    }

    public class BusLowAccelerationSkillSettings
    {
        [DisplayName("XP-Bonus je Rang")]
        [Description("Standard: 0.05, 0.10, 0.15 (+5% bis +15%) | Zusätzlicher XP-Bonus für besonders sanftes und gleichmäßiges Fahren.")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusSkillRankValues Xp { get; set; } = new BusSkillRankValues("0.05", "0.10", "0.15");

        [DisplayName("Umsatz-Bonus (Revenue) je Rang")]
        [Description("Standard: 0.05, 0.10, 0.15 (+5% bis +15%) | Zusätzlicher Vergütungsbonus für sanften Fahrstil ohne ruckartiges Bremsen.")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusSkillRankValues Revenue { get; set; } = new BusSkillRankValues("0.05", "0.10", "0.15");

        [DisplayName("Reduzierte G-Kraft-Empfindlichkeit je Rang")]
        [Description("Standard: 0.10, 0.20, 0.30 (-10% bis -30%) | Verringert, wie stark Passagiere auf starkes Bremsen, Beschleunigen oder enge Kurven reagieren.")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusSkillRankValues SensitivityDecrease { get; set; } = new BusSkillRankValues("0.1", "0.2", "0.3");
    }

    public class BusSatisfactionIncreaseSkillSettings
    {
        [DisplayName("Steigerung positiver Zufriedenheit je Rang")]
        [Description("Standard: 0.10, 0.20, 0.30 (+10% bis +30%) | Erhöht den positiven Zufriedenheitsgewinn der Fahrgäste während einer angenehmen Fahrt.")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusSkillRankValues PositiveSatisfactionIncrease { get; set; } = new BusSkillRankValues("0.1", "0.2", "0.3");
    }

    public class BusEcoDrivingSkillSettings
    {
        [DisplayName("Bus-Spritersparnis je Rang")]
        [Description("Standard: 0.10, 0.20, 0.30 (10% bis 30%) | Prozentuale Treibstoffersparnis beim Fahren von Reisebussen auf Rang 1 bis 3.")]
        [TypeConverter(typeof(ExpandableObjectConverter))]
        public BusSkillRankValues Saved { get; set; } = new BusSkillRankValues("0.10", "0.20", "0.30");
    }
}
