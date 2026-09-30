using System.Reflection;

namespace KairoMods.SkyshipQuestStory;

internal static class GameSignatures
{
    // Compare reflection types to the Cecil notation in the plan; never resolve a Cecil string via Type.GetType.
    internal static string TypeName(Type type)
    {
        if (type.IsByRef) return TypeName(type.GetElementType()!) + "&";
        if (type.IsPointer) return TypeName(type.GetElementType()!) + "*";
        if (type.IsArray) return TypeName(type.GetElementType()!) + "[" + new string(',', type.GetArrayRank() - 1) + "]";
        if (type.IsGenericType)
            return type.GetGenericTypeDefinition().FullName + "<" + string.Join(",", type.GetGenericArguments().Select(TypeName)) + ">";
        return type.FullName ?? type.Name;
    }

    internal static MethodInfo Find(Type type, string name, string[] parameters, string returns, bool isStatic = false)
        => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .SingleOrDefault(method => method.IsStatic == isStatic && method.Name == name && TypeName(method.ReturnType) == returns
                && method.GetParameters().Select(parameter => TypeName(parameter.ParameterType)).SequenceEqual(parameters))
            ?? throw new MissingMethodException(type.FullName, name + "(" + string.Join(",", parameters) + ") -> " + returns);
}
