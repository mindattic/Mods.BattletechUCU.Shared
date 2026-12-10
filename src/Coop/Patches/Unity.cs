using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// Unity objects by reflection. The mod builds without Unity's own assemblies (and without UCU's BattleTech.Common),
    /// so anything typed by them (GameObject, Transform, UnityEvent, GameServerConfiguration, ...) is reached by name.
    /// </summary>
    internal static class Unity
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        internal static object Get(object o, string name)
        {
            if (o == null) return null;
            Type t = o.GetType();
            PropertyInfo p = AccessTools.Property(t, name);
            if (p != null) return p.GetValue(o, null);
            FieldInfo f = AccessTools.Field(t, name);
            if (f != null) return f.GetValue(o);
            throw new MissingMemberException(t.FullName, name);
        }

        internal static void Set(object o, string name, object value)
        {
            Type t = o.GetType();
            PropertyInfo p = AccessTools.Property(t, name);
            if (p != null) { p.SetValue(o, value, null); return; }
            FieldInfo f = AccessTools.Field(t, name) ?? throw new MissingMemberException(t.FullName, name);
            f.SetValue(o, value);
        }

        /// <summary>Calls an instance method, picking the overload whose parameter count matches and whose types accept the arguments.</summary>
        internal static object Call(object o, string name, params object[] args)
        {
            MethodInfo m = Find(o.GetType(), name, args, instance: true) ?? throw new MissingMethodException(o.GetType().FullName, name);
            return m.Invoke(o, args);
        }

        internal static object CallStatic(Type t, string name, params object[] args)
        {
            MethodInfo m = Find(t, name, args, instance: false) ?? throw new MissingMethodException(t?.FullName, name);
            return m.Invoke(null, args);
        }

        static MethodInfo Find(Type t, string name, object[] args, bool instance)
        {
            for (; t != null; t = t.BaseType)
                foreach (MethodInfo m in t.GetMethods(Any | BindingFlags.DeclaredOnly))
                {
                    if (m.Name != name || m.IsGenericMethodDefinition || m.IsStatic == instance) continue;
                    ParameterInfo[] ps = m.GetParameters();
                    if (ps.Length != args.Length) continue;
                    bool ok = true;
                    for (int i = 0; i < ps.Length && ok; i++)
                        ok = args[i] == null ? !ps[i].ParameterType.IsValueType : ps[i].ParameterType.IsInstanceOfType(args[i]);
                    if (ok) return m;
                }
            return null;
        }

        /// <summary>UnityEngine.Object.Instantiate(original, parent).</summary>
        internal static object Instantiate(object original, object parent)
        {
            Type obj = original.GetType();
            while (obj != null && obj.FullName != "UnityEngine.Object") obj = obj.BaseType;
            return CallStatic(obj, "Instantiate", original, parent);
        }

        /// <summary>A Unity object that exists and hasn't been destroyed (Unity's own == null).</summary>
        internal static bool Alive(object o) => o != null && !o.Equals(null);

        static readonly System.Reflection.PropertyInfo CurtainVisible = HarmonyLib.AccessTools.Property(HarmonyLib.AccessTools.TypeByName("BattleTech.UI.LoadingCurtain"), "IsVisible");

        /// <summary>The game's loading screen is up (LoadingCurtain.IsVisible, a Unity type: by name).</summary>
        internal static bool LoadingCurtainUp()
        {
            try { return CurtainVisible != null && (bool)CurtainVisible.GetValue(null, null); }
            catch { return false; }
        }

        /// <summary>Replaces a button's click event with a new one that runs onClick.</summary>
        internal static void OnClick(object button, Action onClick)
        {
            FieldInfo f = AccessTools.Field(button.GetType(), "OnClicked");
            object unityEvent = Activator.CreateInstance(f.FieldType);
            f.SetValue(button, unityEvent);
            MethodInfo add = f.FieldType.GetMethod("AddListener");
            Type actionType = add.GetParameters()[0].ParameterType; // UnityEngine.Events.UnityAction
            add.Invoke(unityEvent, new object[] { Delegate.CreateDelegate(actionType, onClick, typeof(Action).GetMethod("Invoke")) });
        }
    }
}
