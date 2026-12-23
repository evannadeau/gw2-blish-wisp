using Blish_HUD;
using Wisp.Interfaces;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Wisp.Models;

namespace Wisp.Services
{
    // Phase 16: the only reflection into Pathing in the module -- lifted from the deleted
    // PathingProbeService's GetPackInitiator/GetProp, same guards and once-per-session logging.
    // Target chain (verified against docs/PATHING-PR.md and a local clone of the Pathing module's source):
    // PathingModule.PackInitiator -> .PackState -> .CategoryStates -> SetInactive(string, bool) /
    // GetNamespaceInactive(string). TryHasCategory also reads CategoryStates._evaluatedRoot and calls its
    // instance Find(string). Nothing else in the module may reflect into Pathing.
    //
    // 0.13.0 (docs/NO-SPOILERS-DESIGN.md) adds the hide buttons' reach: PackState.RootCategory (the live tree, a
    // TmfLib Category that enumerates its children), PackInitiator.IsLoading, CategoryStates.GetCategoryInactive(Category)
    // for a category's own state and SetInactive(Category, bool), the overload with no Find per write. Checked against
    // Pathing's source at 9808b0d (State/CategoryStates.cs) and TmfLib 3.0.0-preview.1 (Model/Category.cs).
    public class PathingBridge : IPathingBridge
    {
        private const string PathingNamespace = "bh.community.pathing";

        // Writes per frame for a hide or restore pass (docs/NO-SPOILERS-DESIGN.md: about 2,000).
        private const int PassChunkSize = 2000;

        private readonly Logger logger;

        private object cachedModuleInstance;
        private object cachedCategoryStates;
        private MethodInfo getNamespaceInactiveMethod;
        private MethodInfo setInactiveMethod;
        private FieldInfo evaluatedRootField;
        private Type findResolvedForType;
        private MethodInfo findMethod;
        private bool loggedMissing;
        private bool loggedShapeMismatch;
        private bool loggedCategoryTreeUnreadable;
        private bool loggedHideShapeMismatch;

        private object cachedPackInitiator;
        private object cachedPackState;
        private MethodInfo getCategoryInactiveMethod;
        private MethodInfo setInactiveCategoryMethod;
        private Type categoryMembersType;
        private PropertyInfo categoryNamespaceProperty;
        private PropertyInfo categoryDisplayNameProperty;
        private PropertyInfo categoryExplicitAttributesProperty;
        private PropertyInfo categoryCountProperty;
        private MethodInfo categoryFindMethod;
        private Type attributeSetType;
        private MethodInfo attributeTryGetValueMethod;

        // Hide and restore passes, oldest first; Update steps the head one chunk per frame.
        private readonly object passLock = new object();
        private readonly Queue<ChunkedPass> passes = new Queue<ChunkedPass>();

        public PathingBridge(Logger logger)
        {
            this.logger = logger;
        }

        public bool IsAvailable => this.ResolveCategoryStates() != null;

        public bool TryGetInactive(string categoryNamespace, out bool inactive)
        {
            inactive = false;

            var categoryStates = this.ResolveCategoryStates();
            if (categoryStates is null)
            {
                return false;
            }

            try
            {
                inactive = (bool)this.getNamespaceInactiveMethod.Invoke(categoryStates, new object[] { categoryNamespace });
                return true;
            }
            catch (Exception ex)
            {
                this.LogShapeMismatchOnce(ex);
                return false;
            }
        }

        // GetNamespaceInactive returns false for a namespace Pathing has never heard of, so it can't tell
        // "active" from "pack not loaded". Pathing's own lookup is _evaluatedRoot.Find(ns) (null when the
        // category isn't there); call the same thing. _evaluatedRoot is null until Pathing has evaluated
        // its categories -- that's "unknown" (false), not "missing". If the tree can't be read this returns
        // false, so callers show nothing extra.
        public bool TryHasCategory(string categoryNamespace, out bool exists)
        {
            exists = false;

            var categoryStates = this.ResolveCategoryStates();
            if (categoryStates is null)
            {
                return false;
            }

            try
            {
                this.evaluatedRootField = this.evaluatedRootField ?? categoryStates.GetType().GetField("_evaluatedRoot", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                var root = this.evaluatedRootField?.GetValue(categoryStates);

                if (this.evaluatedRootField is null)
                {
                    this.LogCategoryTreeUnreadableOnce(null);
                    return false;
                }

                if (root is null)
                {
                    return false;
                }

                var rootType = root.GetType();
                if (this.findResolvedForType != rootType)
                {
                    this.findResolvedForType = rootType;
                    this.findMethod = rootType.GetMethod("Find", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(string) }, null);
                }

                if (this.findMethod is null)
                {
                    this.LogCategoryTreeUnreadableOnce(null);
                    return false;
                }

                var found = this.findMethod.Invoke(root, new object[] { categoryNamespace });

                exists = found != null;
                return true;
            }
            catch (Exception ex)
            {
                this.LogCategoryTreeUnreadableOnce(ex);
                return false;
            }
        }

        public bool TrySetInactive(string categoryNamespace, bool inactive)
        {
            var categoryStates = this.ResolveCategoryStates();
            if (categoryStates is null)
            {
                return false;
            }

            try
            {
                _ = this.setInactiveMethod.Invoke(categoryStates, new object[] { categoryNamespace, inactive });
                return true;
            }
            catch (Exception ex)
            {
                this.LogShapeMismatchOnce(ex);
                return false;
            }
        }

        public bool IsLoading
        {
            get
            {
                try
                {
                    return this.ResolveCategoryStates() != null && GetProp(this.cachedPackInitiator, "IsLoading") is bool loading && loading;
                }
                catch (Exception ex)
                {
                    this.LogHideShapeMismatchOnce(ex);
                    return false;
                }
            }
        }

        public bool IsTreeReady
        {
            get
            {
                try
                {
                    var categoryStates = this.ResolveCategoryStates();
                    if (categoryStates is null || this.getCategoryInactiveMethod is null || this.setInactiveCategoryMethod is null)
                    {
                        return false;
                    }

                    if (GetProp(this.cachedPackInitiator, "IsLoading") is bool loading && loading)
                    {
                        return false;
                    }

                    var root = GetProp(this.cachedPackState, "RootCategory");
                    return root != null && this.ResolveCategoryMembers(root) && (int)this.categoryCountProperty.GetValue(root) > 0;
                }
                catch (Exception ex)
                {
                    this.LogHideShapeMismatchOnce(ex);
                    return false;
                }
            }
        }

        public bool TryGetRawInactive(string categoryNamespace, out bool inactive)
        {
            inactive = false;

            var categoryStates = this.ResolveCategoryStates();
            if (categoryStates is null || this.getCategoryInactiveMethod is null)
            {
                return false;
            }

            try
            {
                var root = GetProp(this.cachedPackState, "RootCategory");
                if (root is null || !this.ResolveCategoryMembers(root))
                {
                    return false;
                }

                var category = this.categoryFindMethod.Invoke(root, new object[] { categoryNamespace });
                if (category is null)
                {
                    return false;
                }

                inactive = (bool)this.getCategoryInactiveMethod.Invoke(categoryStates, new[] { category });
                return true;
            }
            catch (Exception ex)
            {
                this.LogHideShapeMismatchOnce(ex);
                return false;
            }
        }

        // Walks the live tree once, depth first, a parent before its children. Call on the main thread: Pathing
        // builds the tree on its own loader thread, and IsTreeReady (not loading) is checked first.
        public bool TryGetCategories(out IReadOnlyList<PathingCategoryInfo> categories)
        {
            categories = null;

            if (!this.IsTreeReady)
            {
                return false;
            }

            try
            {
                var stopwatch = Stopwatch.StartNew();
                var categoryStates = this.cachedCategoryStates;
                var root = GetProp(this.cachedPackState, "RootCategory");
                var result = new List<PathingCategoryInfo>();
                var stack = new Stack<object>();

                foreach (var child in ((IEnumerable)root).Cast<object>().Reverse())
                {
                    stack.Push(child);
                }

                while (stack.Count > 0)
                {
                    var category = stack.Pop();
                    var ns = this.categoryNamespaceProperty.GetValue(category) as string;
                    var name = this.categoryDisplayNameProperty.GetValue(category) as string;
                    var inactive = (bool)this.getCategoryInactiveMethod.Invoke(categoryStates, new[] { category });
                    result.Add(new PathingCategoryInfo(ns, name, this.ReadAchievementId(category), inactive, category));

                    foreach (var child in ((IEnumerable)category).Cast<object>().Reverse())
                    {
                        stack.Push(child);
                    }
                }

                this.logger.Debug($"Pathing bridge: read {result.Count} categories in {stopwatch.ElapsedMilliseconds} ms.");
                categories = result;
                return result.Count > 0;
            }
            catch (Exception ex)
            {
                this.LogHideShapeMismatchOnce(ex);
                categories = null;
                return false;
            }
        }

        public Task<PassResult> SetInactiveManyAsync(IReadOnlyList<PathingCategoryInfo> items, bool inactive)
        {
            var pass = new ChunkedPass(items, c => this.SetCategoryInactive(c, inactive), PassChunkSize);

            lock (this.passLock)
            {
                this.passes.Enqueue(pass);
            }

            return pass.Completion;
        }

        // 0.13.0: called once per frame from Module.Update (Blish's main thread). Runs one chunk of the oldest pass; if
        // Pathing went away, the passes end with the rest marked failed.
        public void Update()
        {
            ChunkedPass pass;

            lock (this.passLock)
            {
                if (this.passes.Count == 0)
                {
                    return;
                }

                pass = this.passes.Peek();
            }

            if (this.ResolveCategoryStates() is null)
            {
                this.CancelPasses();
                return;
            }

            // Stepped outside the lock: completing a pass runs its awaiting caller inline, which may queue another.
            if (pass.Step())
            {
                lock (this.passLock)
                {
                    if (this.passes.Count > 0 && ReferenceEquals(this.passes.Peek(), pass))
                    {
                        _ = this.passes.Dequeue();
                    }
                }
            }
        }

        public void CancelPasses()
        {
            List<ChunkedPass> pending;

            lock (this.passLock)
            {
                pending = this.passes.ToList();
                this.passes.Clear();
            }

            foreach (var pass in pending)
            {
                pass.Cancel();
            }
        }

        private bool SetCategoryInactive(PathingCategoryInfo item, bool inactive)
        {
            if (item.Handle is null)
            {
                return this.TrySetInactive(item.Namespace, inactive);
            }

            var categoryStates = this.ResolveCategoryStates();
            if (categoryStates is null || this.setInactiveCategoryMethod is null)
            {
                return false;
            }

            try
            {
                _ = this.setInactiveCategoryMethod.Invoke(categoryStates, new[] { item.Handle, (object)inactive });
                return true;
            }
            catch (Exception ex)
            {
                this.LogHideShapeMismatchOnce(ex);
                return false;
            }
        }

        // The category's own "achievementid" attribute (Pathing's CategoryAttributeUtil.TryGetAchievementId reads the same
        // ExplicitAttributes), or NoAchievement.
        private int ReadAchievementId(object category)
        {
            var attributes = this.categoryExplicitAttributesProperty?.GetValue(category);
            if (attributes is null)
            {
                return PathingCategoryInfo.NoAchievement;
            }

            var type = attributes.GetType();
            if (this.attributeSetType != type)
            {
                this.attributeSetType = type;
                this.attributeTryGetValueMethod = type.GetMethod("TryGetValue", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(string), typeof(string).MakeByRefType() }, null);
            }

            if (this.attributeTryGetValueMethod is null)
            {
                return PathingCategoryInfo.NoAchievement;
            }

            var args = new object[] { "achievementid", null };
            return (bool)this.attributeTryGetValueMethod.Invoke(attributes, args)
                && int.TryParse(args[1] as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                ? id
                : PathingCategoryInfo.NoAchievement;
        }

        private bool ResolveCategoryMembers(object category)
        {
            var type = category.GetType();
            if (this.categoryMembersType == type)
            {
                return this.categoryNamespaceProperty != null && this.categoryFindMethod != null;
            }

            this.categoryMembersType = type;
            const BindingFlags Public = BindingFlags.Instance | BindingFlags.Public;
            this.categoryNamespaceProperty = type.GetProperty("Namespace", Public);
            this.categoryDisplayNameProperty = type.GetProperty("DisplayName", Public);
            this.categoryExplicitAttributesProperty = type.GetProperty("ExplicitAttributes", Public);
            this.categoryCountProperty = type.GetProperty("Count", Public);
            this.categoryFindMethod = type.GetMethod("Find", Public, null, new[] { typeof(string) }, null);

            var ok = this.categoryNamespaceProperty != null && this.categoryDisplayNameProperty != null && this.categoryCountProperty != null
                && this.categoryFindMethod != null && typeof(IEnumerable).IsAssignableFrom(type);

            if (!ok)
            {
                this.categoryNamespaceProperty = null;
                this.categoryFindMethod = null;
                this.LogHideShapeMismatchOnce(null);
            }

            return ok;
        }

        private void LogHideShapeMismatchOnce(Exception ex)
        {
            if (this.loggedHideShapeMismatch)
            {
                return;
            }

            // Its own flag, like the tree-read one, so it can't hide (or be hidden by) a Pack items failure.
            this.loggedHideShapeMismatch = true;
            this.logger.Error(ex, "Pathing bridge: Pathing's category tree didn't match what the hide buttons expect (RootCategory, GetCategoryInactive, SetInactive(category)); Hide all, Hide story items and Restore stay off until this is fixed.");
        }

        // Caches the resolved MethodInfos after the first success; re-resolves if Pathing's
        // ModuleInstance changes (disabled/re-enabled), same as the probe's attach lifecycle.
        private object ResolveCategoryStates()
        {
            var moduleInstance = GetPathingModuleInstance(this.logger, ref this.loggedMissing);
            if (moduleInstance is null)
            {
                this.cachedModuleInstance = null;
                this.cachedCategoryStates = null;
                return null;
            }

            if (ReferenceEquals(moduleInstance, this.cachedModuleInstance) && this.cachedCategoryStates != null)
            {
                return this.cachedCategoryStates;
            }

            this.cachedModuleInstance = moduleInstance;
            this.cachedCategoryStates = null;
            this.getNamespaceInactiveMethod = null;
            this.setInactiveMethod = null;
            this.evaluatedRootField = null;
            this.findResolvedForType = null;
            this.findMethod = null;
            this.cachedPackInitiator = null;
            this.cachedPackState = null;
            this.getCategoryInactiveMethod = null;
            this.setInactiveCategoryMethod = null;

            var packInitiator = GetProp(moduleInstance, "PackInitiator");
            var packState = GetProp(packInitiator, "PackState");
            var categoryStates = GetProp(packState, "CategoryStates");

            if (categoryStates is null)
            {
                if (!this.loggedMissing)
                {
                    this.loggedMissing = true;
                    this.logger.Info("Pathing bridge: Pathing loaded but PackInitiator/PackState/CategoryStates isn't ready yet; will retry.");
                }

                return null;
            }

            var categoryStatesType = categoryStates.GetType();
            this.getNamespaceInactiveMethod = categoryStatesType.GetMethod("GetNamespaceInactive", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(string) }, null);
            this.setInactiveMethod = categoryStatesType.GetMethod("SetInactive", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(string), typeof(bool) }, null);

            if (this.getNamespaceInactiveMethod is null || this.setInactiveMethod is null)
            {
                this.LogShapeMismatchOnce(null);
                return null;
            }

            // 0.13.0: the PathingCategory overloads. Missing ones only switch the hide buttons off (logged), never Pack items.
            var overloads = categoryStatesType.GetMethods(BindingFlags.Instance | BindingFlags.Public);
            this.getCategoryInactiveMethod = overloads.FirstOrDefault(m => m.Name == "GetCategoryInactive" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType != typeof(string));
            this.setInactiveCategoryMethod = overloads.FirstOrDefault(m => m.Name == "SetInactive" && m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType != typeof(string) && m.GetParameters()[1].ParameterType == typeof(bool));

            this.cachedPackInitiator = packInitiator;
            this.cachedPackState = packState;
            this.cachedCategoryStates = categoryStates;
            return this.cachedCategoryStates;
        }

        private static object GetPathingModuleInstance(Logger logger, ref bool loggedMissing)
        {
            try
            {
                var pathing = GameService.Module.Modules.FirstOrDefault(m => string.Equals(m.Manifest?.Namespace, PathingNamespace, StringComparison.OrdinalIgnoreCase));
                if (pathing is null || !pathing.Enabled || pathing.ModuleInstance is null)
                {
                    if (!loggedMissing)
                    {
                        loggedMissing = true;
                        logger.Info(pathing is null
                            ? "Pathing bridge: Pathing module not installed; Pack items does nothing."
                            : "Pathing bridge: Pathing module installed but not enabled/loaded yet; will retry.");
                    }

                    return null;
                }

                return pathing.ModuleInstance;
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "Pathing bridge: failed to locate Pathing module.");
                return null;
            }
        }

        private static object GetProp(object target, string name)
        {
            if (target is null)
            {
                return null;
            }

            var prop = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            return prop?.GetValue(target);
        }

        private void LogShapeMismatchOnce(Exception ex)
        {
            if (this.loggedShapeMismatch)
            {
                return;
            }

            // Error, not Warn (2.0.4), so it reaches Sentry: Pathing changed its internals and hunt mode is
            // dead for everyone running both modules. Once per session, so it can't flood.
            this.loggedShapeMismatch = true;
            this.logger.Error(ex, "Pathing bridge: Pathing's CategoryStates shape didn't match what we expect; Pack items will do nothing until this is fixed.");
        }

        private void LogCategoryTreeUnreadableOnce(Exception ex)
        {
            if (this.loggedCategoryTreeUnreadable)
            {
                return;
            }

            // Separate from the shape-mismatch flag so a failure here can't hide (or be hidden by) a hunt-mode
            // failure. Error for the same reason: it means Pathing changed its internals.
            this.loggedCategoryTreeUnreadable = true;
            this.logger.Error(ex, "Pathing bridge: couldn't read Pathing's category tree (_evaluatedRoot.Find); the pack-not-enabled hint won't show until this is fixed.");
        }
    }
}
