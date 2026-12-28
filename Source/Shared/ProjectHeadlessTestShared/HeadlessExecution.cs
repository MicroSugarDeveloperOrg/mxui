using System.Reflection;

namespace MicroSugar.Mxui.Headless;

internal static class HeadlessExecution
{
    public static async Task<T> Run<T>(Assembly assembly, Func<Task<T>> execute)
    {
        var type = assembly.GetCustomAttribute<HeadlessTestApplicationAttribute>()?.ApplicationType;
        if (type is null || !typeof(MxuiApplication).IsAssignableFrom(type) || type.IsAbstract ||
            type.ContainsGenericParameters || type.GetConstructor(Type.EmptyTypes) is null)
            throw new InvalidOperationException("Specify [assembly: HeadlessTestApplication(typeof(App))] with a concrete MxuiApplication and a public parameterless constructor.");

        await using var session = HeadlessSession.Start(() =>
            ApplicationBuilder.UseMxuiApp(() => (MxuiApplication)Activator.CreateInstance(type)!));
        return await session.Dispatch(execute);
    }
}
