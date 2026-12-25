#if SPT5
using System;
using System.Linq.Expressions;
using System.Reflection;
using HarmonyLib;

namespace Orbit.Helpers;

// SPT 5.0 port: the interop exposes every game field as a property of the same name (it reads and writes the
// native object), so AccessTools.Field on a game type finds nothing. These take either kind, so the same code
// works for game types (properties) and managed mod types (fields).
internal static class GameField
{
    // SPT 5.0: callers probe for members that 1.3.5 removed and handle null themselves. AccessTools.Property/Field
    // log a HarmonyX warning for every miss, so search the type chain quietly instead (same lookup order).
    internal static MemberInfo Find(Type type, string name)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            | BindingFlags.Static | BindingFlags.DeclaredOnly;
        for (var t = type; t != null; t = t.BaseType)
        {
            MemberInfo member = (MemberInfo)t.GetProperty(name, all) ?? t.GetField(name, all);
            if (member != null) return member;
        }
        return null;
    }

    internal static Type TypeOf(MemberInfo member) => member switch
    {
        PropertyInfo p => p.PropertyType,
        FieldInfo f => f.FieldType,
        _ => null,
    };

    internal static Expression Access(Expression instance, MemberInfo member) => member switch
    {
        PropertyInfo p => Expression.Property(instance, p),
        FieldInfo f => Expression.Field(instance, f),
        _ => throw new ArgumentException("Not a field or property", nameof(member)),
    };

    internal static object Get(MemberInfo member, object instance) => member switch
    {
        PropertyInfo p => p.GetValue(instance),
        FieldInfo f => f.GetValue(instance),
        _ => null,
    };

    internal static void Set(MemberInfo member, object instance, object value)
    {
        if (member is PropertyInfo p) p.SetValue(instance, value);
        else if (member is FieldInfo f) f.SetValue(instance, value);
    }

    internal static Func<TOwner, TValue> Getter<TOwner, TValue>(string name)
    {
        var member = Find(typeof(TOwner), name);
        if (member == null || !typeof(TValue).IsAssignableFrom(TypeOf(member))) return null;
        var owner = Expression.Parameter(typeof(TOwner), "owner");
        return Expression.Lambda<Func<TOwner, TValue>>(Expression.Convert(Access(owner, member), typeof(TValue)), owner).Compile();
    }
}
#endif
