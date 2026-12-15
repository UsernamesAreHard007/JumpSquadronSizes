using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Data.SQLite;
using AuroraPatch;
using HarmonyLib;

// =====================================================================================
//  JumpSquadronSizes                                              Aurora C# 3.3.1
//
//  Vanilla jump drives start at a maximum squadron size of 3 (cost x1.0), researched as
//  "Max Jump Squadron Size - 3 (Cost x 1.0)" and then 4, 5, 6 ... at rising cost. This adds two smaller sizes that
//  arrive in the same instant as size 3:
//
//      Max Jump Squadron Size - 2 (Cost x 0.9)      the jump ship plus one other
//      Max Jump Squadron Size - 1 (Cost x 0.8)      the jump ship alone
//
//  They appear in the Jump Engine design window's squadron-size drop-down for any empire that has researched
//  size 3 (including empires that already had it when the mod was installed). They never show in the research list.
//
//  HOW THE GAME DOES IT (original behavior traced in 2.7.1; the 3.3.1 database layout and template rows were rechecked)
//    * The Jump Engines research category (22) fills its second drop-down from the techs of type 7 "Max Jump
//      Squadron Size" that the empire knows. Each is a row of FCT_TechSystem: AdditionalInfo = ships in the squadron,
//      AdditionalInfo2 = cost multiplier. Size 3 is tech 819 (needs Jump Point Theory, 738, 1000 RP); each larger size
//      requires the one before it.
//    * The jump drive designer (a0.a5 #473) uses the tech directly: "maxSquadron = tech.AdditionalInfo" and
//      "cost = engineSize / efficiency x tech.AdditionalInfo2 x radiusTech.AdditionalInfo2 x 5". Nothing assumes a
//      minimum of 3; the drive is named J<size>(<squadron>-<radius>), so these come out as e.g. J10600(1-50).
//    * ag.ci(io tech, ...), the "give this tech to an empire" routine, finishes by giving the empire every tech with
//      AutomaticResearch = 1 and Prerequisite1 = the tech it just gave. Techs flagged that way are hidden from the
//      research lists ("show next tech" skips them) but, once known, appear in design drop-downs like any other.
//    * Aurora re-reads the shared templates (GameID 0) every time a game loads (a0.o6: a0.a6(false) for techs) and
//      only then seeds its ID counters from max(id)+1, and its save re-writes those rows from memory. So real
//      GameID 0 rows are loaded and kept like any vanilla tech.
//
//  WHAT THIS MOD DOES
//    Before the templates are read (once at startup, and again as a prefix on the tech loader whenever a game loads)
//    it makes sure, in AuroraDB.db:
//      1. the new tech rows exist (cloned from tech 819, so every other column matches the vanilla size techs);
//      2. each has AutomaticResearch = 1 and Prerequisite1 = UnlockWithTechId;
//      3. every empire that already knows UnlockWithTechId knows them too.
//    No fixed IDs: a row is found by its squadron size (among the hidden automatic type-7 techs, so a visible vanilla
//    tech is never touched), and a missing one takes max(TechSystemID) + 1 (done before Aurora
//    seeds its counters, so it can never collide with anything, including another mod's rows). Re-running is
//    harmless and only changes what differs, so you can edit the knobs and restart.
// =====================================================================================

namespace JumpSquadronSizes
{
    public class JumpSquadronSizes : AuroraPatch.Patch
    {
        // ------------------------------------------------------------------ Tuning knobs

        /// <summary>
        /// The tech whose completion also grants the new sizes. 819 = "Max Jump Squadron Size - 3" (default: you get
        /// sizes 2 and 1 together with size 3). Use 738 for Jump Point Theory to get them one step earlier, as soon as
        /// jump drive research opens up.
        /// </summary>
        public static int UnlockWithTechId = 819;

        /// <summary>The tech copied to make each new row; must be a "Max Jump Squadron Size" tech. 819 is the vanilla size 3.</summary>
        public static int TemplateTechId = 819;

        // Squadron size -> cost multiplier. Add or remove lines freely (each size must be a whole number of 1 or more
        // that vanilla does not already provide: vanilla starts at 3).
        public static readonly SquadronSize[] NewSizes =
        {
            new SquadronSize(2, 0.9),
            new SquadronSize(1, 0.8)
        };

        public override string Description =>
            "Adds Max Jump Squadron Size 2 (cost x0.9) and 1 (cost x0.8), unlocked together with size 3. Aurora 3.3.1.";

        public override IEnumerable<string> Dependencies => new List<string>();

        protected override void Loaded(Harmony harmony)
        {
            foreach (SquadronSize size in NewSizes)
            {
                if (size.Ships < 1 || size.CostMultiplier <= 0)
                {
                    throw new Exception("[JumpSquadronSizes] Every squadron size must be 1 or more with a cost multiplier above 0; mod NOT applied.");
                }
            }

            JumpSquadronDatabase.Configure(this, TemplateTechId, UnlockWithTechId, NewSizes);

            // The 3.3.1 executable has changed obfuscated type layout since 2.7.1.
            // Resolve the old loader name first, then the current main loader type, and finally
            // accept a unique same-assembly a6(bool) -> void candidate. Never patch an ambiguous match.
            MethodInfo techLoader = FindTechLoader();
            if (techLoader != null)
            {
                harmony.Patch(techLoader,
                    new HarmonyMethod(AccessTools.Method(typeof(JumpSquadronDatabase), nameof(JumpSquadronDatabase.TechLoaderPrefix))),
                    null, null, null);
                LogInfo("[JumpSquadronSizes] Hooked shared technology loader: " +
                        techLoader.DeclaringType.FullName + "." + techLoader.Name + "(Boolean).");
            }
            else
            {
                LogWarning("[JumpSquadronSizes] Could not identify one unambiguous 3.3.1 shared technology loader " +
                           "with signature a6(bool) -> void; relying on the startup database insert only. " +
                           "If this build does not expose sizes when loading an existing save, send the AuroraPatch log.");
            }

            // And once right now, before anything has been loaded.
            JumpSquadronDatabase.EnsureRows();
        }

        private MethodInfo FindTechLoader()
        {
            Assembly gameAssembly = typeof(global::a3).Assembly;
            List<MethodInfo> candidates = new List<MethodInfo>();

            // Prefer the legacy type if it still exists, then the current 3.3.1 loader type.
            string[] preferredTypes = { "a0", "a3" };
            foreach (string typeName in preferredTypes)
            {
                Type candidateType = AccessTools.TypeByName(typeName);
                if (candidateType == null || candidateType.Assembly != gameAssembly) continue;
                MethodInfo preferred = FindBooleanLoaderOnType(candidateType);
                if (preferred != null) return preferred;
            }

            // Obfuscated names can move between releases. Search the game assembly, but only
            // patch if the signature identifies exactly one candidate.
            foreach (Type type in GetLoadableTypes(gameAssembly))
            {
                if (type == null) continue;
                MethodInfo method = FindBooleanLoaderOnType(type);
                if (method != null && !candidates.Contains(method)) candidates.Add(method);
            }
            return candidates.Count == 1 ? candidates[0] : null;
        }

        private static MethodInfo FindBooleanLoaderOnType(Type type)
        {
            MethodInfo[] methods;
            try
            {
                methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic |
                                           BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            }
            catch
            {
                return null;
            }

            MethodInfo match = null;
            foreach (MethodInfo method in methods)
            {
                ParameterInfo[] parameters = method.GetParameters();
                if (method.Name != "a6" || method.ReturnType != typeof(void) || parameters.Length != 1 ||
                    parameters[0].ParameterType != typeof(bool)) continue;
                if (match != null) return null;
                match = method;
            }
            return match;
        }

        private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                return e.Types;
            }
        }
    }

    public sealed class SquadronSize
    {
        public readonly int Ships;
        public readonly double CostMultiplier;

        public SquadronSize(int ships, double costMultiplier)
        {
            Ships = ships;
            CostMultiplier = costMultiplier;
        }

        /// <summary>Same wording as vanilla: "Max Jump Squadron Size - 3 (Cost x 1.0)".</summary>
        public string TechName =>
            "Max Jump Squadron Size - " + Ships.ToString(CultureInfo.InvariantCulture) +
            " (Cost x " + CostMultiplier.ToString("0.0##", CultureInfo.InvariantCulture) + ")";

        public string Description
        {
            get
            {
                if (Ships == 1)
                {
                    return "A jump engine with this technology will hold open a jump point only long enough for the jump ship itself to transit";
                }
                return "A jump engine with this technology will hold open a jump point long enough for " + Words(Ships) +
                       " ships to transit, including the jump ship";
            }
        }

        private static string Words(int number)
        {
            string[] words = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };
            return number >= 0 && number < words.Length ? words[number] : number.ToString(CultureInfo.InvariantCulture);
        }
    }

    public static class JumpSquadronDatabase
    {
        private const int SquadronTechType = 7;   // DIM_TechType 7 = "Max Jump Squadron Size"
        private const string ConnectionString = "Data Source=AuroraDB.db;Version=3;Default Timeout=30;";

        // ------------------------------------------------------------------ SQL (also exercised by a test harness)

        private const string SqlReadTemplate =
            "SELECT TechTypeID FROM FCT_TechSystem WHERE TechSystemID = @template AND GameID = 0";

        private const string SqlFindUnlockTech =
            "SELECT Name FROM FCT_TechSystem WHERE TechSystemID = @unlock AND GameID = 0";

        // Our rows are the automatic (hidden) type-7 techs for a given size. A visible (researchable) tech that already
        // provides the size is vanilla or someone else's, so it is never adopted or changed.
        private const string SqlFindOwn =
            "SELECT TechSystemID FROM FCT_TechSystem WHERE TechTypeID = 7 AND GameID = 0 AND AutomaticResearch = 1 " +
            "AND AdditionalInfo = @ships ORDER BY TechSystemID LIMIT 1";

        private const string SqlFindForeign =
            "SELECT Name FROM FCT_TechSystem WHERE TechTypeID = 7 AND GameID = 0 AND AutomaticResearch = 0 " +
            "AND AdditionalInfo = @ships ORDER BY TechSystemID LIMIT 1";

        private const string SqlNextId =
            "SELECT COALESCE(MAX(TechSystemID), 0) + 1 FROM FCT_TechSystem";

        private const string SqlDropClone = "DROP TABLE IF EXISTS temp.jump_squadron_clone";
        private const string SqlMakeClone =
            "CREATE TEMP TABLE jump_squadron_clone AS SELECT * FROM FCT_TechSystem WHERE TechSystemID = @template AND GameID = 0";
        private const string SqlRenumberClone =
            "UPDATE jump_squadron_clone SET TechSystemID = @id, Name = @name";
        private const string SqlInsertClone =
            "INSERT INTO FCT_TechSystem SELECT * FROM jump_squadron_clone";

        // Applied whether the row was just created or already existed; only matches (and so only counts) on a real change.
        // IS NOT is the null-safe inequality.
        private const string SqlTune =
            "UPDATE FCT_TechSystem SET Name = @name, AdditionalInfo = @ships, AdditionalInfo2 = @multiplier, " +
            "Prerequisite1 = @unlock, AutomaticResearch = 1, StartingSystem = 0, TechDescription = @description " +
            "WHERE TechSystemID = @id AND GameID = 0 AND TechTypeID = 7 AND " +
            "(Name IS NOT @name OR AdditionalInfo IS NOT @ships OR AdditionalInfo2 IS NOT @multiplier OR " +
            "Prerequisite1 IS NOT @unlock OR AutomaticResearch IS NOT 1 OR StartingSystem IS NOT 0 OR " +
            "TechDescription IS NOT @description)";

        // Empires that already know the unlock tech get the new tech now; later ones get it from the game's own routine.
        private const string SqlGrantToExistingRaces =
            "INSERT INTO FCT_RaceTech (GameID, TechID, RaceID, Obsolete) " +
            "SELECT r.GameID, @id, r.RaceID, 0 FROM FCT_RaceTech r WHERE r.TechID = @unlock AND NOT EXISTS " +
            "(SELECT 1 FROM FCT_RaceTech x WHERE x.GameID = r.GameID AND x.RaceID = r.RaceID AND x.TechID = @id)";

        // ------------------------------------------------------------------ State

        private static AuroraPatch.Patch _owner;
        private static int _templateTechId = 819;
        private static int _unlockTechId = 819;
        private static SquadronSize[] _sizes = new SquadronSize[0];
        private static bool _reportedProblem;

        internal static void Configure(AuroraPatch.Patch owner, int templateTechId, int unlockTechId, SquadronSize[] sizes)
        {
            _owner = owner;
            _templateTechId = templateTechId;
            _unlockTechId = unlockTechId;
            _sizes = sizes;
        }

        /// <summary>Prefix on the resolved shared-technology loader. "false" means GameID 0 templates are about to be read.</summary>
        public static void TechLoaderPrefix(bool __0)
        {
            if (!__0) EnsureRows();
        }

        // ------------------------------------------------------------------ The work

        public static void EnsureRows()
        {
            try
            {
                if (!File.Exists("AuroraDB.db"))
                {
                    Problem("AuroraDB.db not found in the working directory (" + Directory.GetCurrentDirectory() + "); nothing added.");
                    return;
                }

                int created = 0, tuned = 0, granted = 0;
                List<string> assigned = new List<string>();
                using (SQLiteConnection connection = new SQLiteConnection(ConnectionString))
                {
                    connection.Open();
                    using (SQLiteTransaction transaction = connection.BeginTransaction())
                    {
                        if (!CheckPrerequisites(connection, transaction))
                        {
                            transaction.Rollback();
                            return;
                        }

                        foreach (SquadronSize size in _sizes)
                        {
                            int id = ApplySize(connection, transaction, size, ref created, ref tuned, ref granted);
                            if (id >= 0) assigned.Add(size.Ships + "=#" + id);
                        }
                        transaction.Commit();
                    }
                }

                if ((created > 0 || tuned > 0 || granted > 0) && _owner != null)
                {
                    _owner.LogInfo(string.Format(
                        "[JumpSquadronSizes] Database updated: {0} tech(s) created, {1} updated, {2} empire unlock(s) added. " +
                        "Squadron techs (size=id): {3}.", created, tuned, granted, string.Join(", ", assigned)));
                }
            }
            catch (Exception e)
            {
                Problem("Could not update AuroraDB.db: " + e.Message);
            }
        }

        private static bool CheckPrerequisites(SQLiteConnection connection, SQLiteTransaction transaction)
        {
            object type = Scalar(connection, transaction, SqlReadTemplate, ("@template", _templateTechId));
            if (type == null || Convert.ToInt32(type) != SquadronTechType)
            {
                Problem("Template tech " + _templateTechId + " is missing or is not a 'Max Jump Squadron Size' tech (type 7); nothing added.");
                return false;
            }
            if (Scalar(connection, transaction, SqlFindUnlockTech, ("@unlock", _unlockTechId)) == null)
            {
                Problem("UnlockWithTechId " + _unlockTechId + " does not exist; nothing added.");
                return false;
            }
            return true;
        }

        /// <summary>
        /// Finds this mod's tech for the size (or creates it with the next free id), tunes it and unlocks it for current
        /// empires. Returns the tech id, or -1 if the size is already provided by a researchable (non-mod) tech.
        /// </summary>
        private static int ApplySize(SQLiteConnection connection, SQLiteTransaction transaction, SquadronSize size,
            ref int created, ref int tuned, ref int granted)
        {
            string name = size.TechName;
            object foreign = Scalar(connection, transaction, SqlFindForeign, ("@ships", (double)size.Ships));
            if (foreign != null)
            {
                Problem("Squadron size " + size.Ships + " is already provided by the researchable tech '" + foreign +
                        "'; not adding a duplicate.");
                return -1;
            }

            object existing = Scalar(connection, transaction, SqlFindOwn, ("@ships", (double)size.Ships));
            int id;
            if (existing == null)
            {
                // Next id is read inside the same transaction, so two rows never get the same one. Aurora seeds its own
                // counters from max(id) after the templates load, so this can never collide with a later tech either.
                id = Convert.ToInt32(Scalar(connection, transaction, SqlNextId));
                Run(connection, transaction, SqlDropClone);
                Run(connection, transaction, SqlMakeClone, ("@template", _templateTechId));
                Run(connection, transaction, SqlRenumberClone, ("@id", id), ("@name", name));
                Run(connection, transaction, SqlInsertClone);
                Run(connection, transaction, SqlDropClone);
                created++;
            }
            else
            {
                id = Convert.ToInt32(existing);
            }

            int changed = Run(connection, transaction, SqlTune,
                ("@ships", (double)size.Ships), ("@multiplier", size.CostMultiplier), ("@unlock", _unlockTechId),
                ("@description", size.Description), ("@id", id), ("@name", name));
            if (existing != null) tuned += changed;

            granted += Run(connection, transaction, SqlGrantToExistingRaces, ("@id", id), ("@unlock", _unlockTechId));
            return id;
        }

        private static object Scalar(SQLiteConnection connection, SQLiteTransaction transaction, string sql,
            params (string Name, object Value)[] parameters)
        {
            using (SQLiteCommand command = new SQLiteCommand(sql, connection, transaction))
            {
                foreach ((string Name, object Value) parameter in parameters)
                {
                    command.Parameters.AddWithValue(parameter.Name, parameter.Value);
                }
                object value = command.ExecuteScalar();
                return value == DBNull.Value ? null : value;
            }
        }

        private static int Run(SQLiteConnection connection, SQLiteTransaction transaction, string sql,
            params (string Name, object Value)[] parameters)
        {
            using (SQLiteCommand command = new SQLiteCommand(sql, connection, transaction))
            {
                foreach ((string Name, object Value) parameter in parameters)
                {
                    command.Parameters.AddWithValue(parameter.Name, parameter.Value);
                }
                return command.ExecuteNonQuery();
            }
        }

        private static void Problem(string message)
        {
            if (_reportedProblem || _owner == null) return;
            _reportedProblem = true;
            _owner.LogError("[JumpSquadronSizes] " + message);
        }
    }
}
