// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public abstract class RelevantObjectsGenerator
    {
        public GeneratorSettings Settings { get; protected set; }

        public abstract string Name { get; }
        public abstract string Tooltip { get; }
        public abstract GeneratorType GeneratorType { get; }
        public virtual GeneratorTemporalPositioning TemporalPositioning => GeneratorTemporalPositioning.Average;

        private bool? requiresDeepSearch;

        /// <summary>
        /// Indicates whether this generator requires access to objects across multiple inception layers.
        /// Automatically true if any generator method depends on combinations of objects originating on different layers
        /// (e.g. Points from Layer 1 and Lines/Circles from Layer 2).
        /// </summary>
        public virtual bool RequiresDeepSearch
        {
            get
            {
                if (requiresDeepSearch.HasValue)
                    return requiresDeepSearch.Value;

                var methodInfos = GetGeneratorMethodInfos();
                for (int i = 0; i < methodInfos.Length; i++)
                {
                    var deps = methodInfos[i].Dependencies;
                    if (deps.Length <= 1) continue;

                    bool hasPoint = false;
                    bool hasLineOrCircle = false;

                    for (int j = 0; j < deps.Length; j++)
                    {
                        var t = deps[j];
                        if (t == typeof(RelevantPoint))
                            hasPoint = true;
                        else if (t == typeof(RelevantLine) || t == typeof(RelevantCircle))
                            hasLineOrCircle = true;
                    }

                    if (hasPoint && hasLineOrCircle)
                    {
                        requiresDeepSearch = true;
                        return true;
                    }
                }

                requiresDeepSearch = false;
                return false;
            }
        }

        protected RelevantObjectsGenerator()
        {
            Settings = new(this);
            if (RequiresDeepSearch)
                Settings.IsDeep.Value = true;
        }

        protected RelevantObjectsGenerator(GeneratorSettings settings)
        {
            Settings = settings;
            Settings.Generator = this;
            if (RequiresDeepSearch)
                Settings.IsDeep.Value = true;
        }

        /// <summary>
        /// Configures generator settings and primary selection predicates concisely.
        /// </summary>
        protected void ConfigureSettings(
            bool isActive = false,
            bool isSequential = false,
            bool isDeep = false,
            bool generatesInheritable = true,
            double relevancyRatio = 0.8,
            double? minRelevancy = null,
            bool needSelected = false,
            bool needLocked = false,
            bool needGeneratedByThis = false,
            bool needGeneratedNotByThis = false)
        {
            Settings.Configure(isActive, isSequential, isDeep, relevancyRatio, generatesInheritable);

            if (needSelected || needLocked || needGeneratedByThis || needGeneratedNotByThis || minRelevancy.HasValue)
            {
                Settings.AddInputPredicate(
                    needSelected: needSelected,
                    needLocked: needLocked,
                    needGeneratedByThis: needGeneratedByThis,
                    needGeneratedNotByThis: needGeneratedNotByThis,
                    minRelevancy: minRelevancy ?? 0.0);
            }
            else
            {
                Settings.SyncFromPredicates();
            }
        }

        public virtual void ResetSettingsToDefaults()
        {
            try
            {
                var defGen = (RelevantObjectsGenerator?)Activator.CreateInstance(GetType());
                if (defGen is not null)
                {
                    bool wasActive = Settings.IsActive.Value;
                    Settings.CopyFrom(defGen.Settings);
                    Settings.IsActive.Value = wasActive;
                }
            }
            catch
            {
                // Fallback: keep current settings if reflection fails
            }
        }

        private MethodInfo[]? generatorMethods;

        public MethodInfo[] GetGeneratorMethods()
        {
            if (generatorMethods is not null) return generatorMethods;

            var all = GetType().GetMethods();
            var list = new List<MethodInfo>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].GetCustomAttribute<RelevantObjectsGeneratorMethodAttribute>() is not null)
                    list.Add(all[i]);
            }

            if (list.Count == 0)
                throw new InvalidOperationException($"Type {GetType()} does not define any method with [RelevantObjectsGeneratorMethod].");

            return generatorMethods = list.ToArray();
        }

        private GeneratorMethodInfo[]? generatorMethodInfos;

        public GeneratorMethodInfo[] GetGeneratorMethodInfos()
        {
            if (generatorMethodInfos is not null) return generatorMethodInfos;

            var methods = GetGeneratorMethods();
            var infos = new GeneratorMethodInfo[methods.Length];
            for (int i = 0; i < methods.Length; i++)
                infos[i] = new GeneratorMethodInfo(methods[i]);

            return generatorMethodInfos = infos;
        }

        public static Type[] GetDependencies(MethodInfo generatorMethodInfo)
        {
            var parameters = generatorMethodInfo.GetParameters();
            var types = new Type[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
                types[i] = parameters[i].ParameterType;
            return types;
        }

        public static Type GetReturnType(MethodInfo generatorMethodInfo) =>
            generatorMethodInfo.ReturnType;

        public override string ToString() => Name;
    }

    /// <summary>
    /// Cached metadata for a generator method decorated with <see cref="RelevantObjectsGeneratorMethodAttribute"/>,
    /// avoiding repeated reflection and parameter type array allocations during regeneration loops.
    /// </summary>
    public sealed class GeneratorMethodInfo
    {
        public MethodInfo Method { get; }
        public Type[] Dependencies { get; }
        public Type ReturnType { get; }

        private readonly Func<RelevantObjectsGenerator, object[], object?> invoker;

        public GeneratorMethodInfo(MethodInfo method)
        {
            Method = method;
            var parameters = method.GetParameters();
            Dependencies = new Type[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
                Dependencies[i] = parameters[i].ParameterType;
            ReturnType = method.ReturnType;

            invoker = createInvoker(method, Dependencies);
        }

        private static Func<RelevantObjectsGenerator, object[], object?> createInvoker(MethodInfo method, Type[] parameterTypes)
        {
            try
            {
                var genParam = Expression.Parameter(typeof(RelevantObjectsGenerator), "gen");
                var paramsParam = Expression.Parameter(typeof(object[]), "parameters");

                var targetGen = Expression.Convert(genParam, method.DeclaringType!);
                var args = new Expression[parameterTypes.Length];

                for (int i = 0; i < parameterTypes.Length; i++)
                {
                    var arrayElem = Expression.ArrayIndex(paramsParam, Expression.Constant(i));
                    args[i] = Expression.Convert(arrayElem, parameterTypes[i]);
                }

                var callExpr = Expression.Call(targetGen, method, args);
                Expression body = method.ReturnType == typeof(void)
                    ? Expression.Block(callExpr, Expression.Constant(null, typeof(object)))
                    : Expression.Convert(callExpr, typeof(object));

                return Expression.Lambda<Func<RelevantObjectsGenerator, object[], object?>>(body, genParam, paramsParam).Compile();
            }
            catch
            {
                return (generator, parameters) => method.Invoke(generator, parameters);
            }
        }

        public object? Invoke(RelevantObjectsGenerator generator, object[] parameters) =>
            invoker(generator, parameters);
    }
}
