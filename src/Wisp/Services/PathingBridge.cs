using Blish_HUD;
using Wisp.Interfaces;
using System;
using System.Linq;
using System.Reflection;

namespace Wisp.Services
{
    // Phase 16: the only reflection into Pathing in the module -- lifted from the deleted
    // PathingProbeService's GetPackInitiator/GetProp, same guards and once-per-session logging.
    // Target chain (verified against docs/PATHING-PR.md and a local clone of the Pathing module's source):
    // PathingModule.PackInitiator -> .PackState -> .CategoryStates -> SetInactive(string, bool) /
    // GetNamespaceInactive(string). TryHasCategory also reads CategoryStates._evaluatedRoot and calls its
    // instance Find(string). Nothing else in the module may reflect into Pathing.
    public class PathingBridge : IPathingBridge
    {
        private const string PathingNamespace = "bh.community.pathing";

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
