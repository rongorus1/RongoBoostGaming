using System.Windows;
using System.Windows.Threading;

namespace RongoBoost.App.Services;

/// <summary>
/// Pequeño ayudante para volver al hilo de interfaz desde trabajo en segundo
/// plano, sin depender de contenedores ni de sincronización propia.
/// </summary>
public static class UiDispatcher
{
    /// <summary>True si el hilo actual es el de la interfaz (o no hay Application).</summary>
    public static bool IsOnUiThread
    {
        get
        {
            var dispatcher = Application.Current?.Dispatcher;
            return dispatcher is null || dispatcher.CheckAccess();
        }
    }

    /// <summary>
    /// Ejecuta la acción en el hilo de interfaz, de forma síncrona si ya se está
    /// en él. Sin <see cref="Application"/> (por ejemplo, en un test) ejecuta
    /// en el hilo actual.
    /// </summary>
    public static void Invoke(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return;
        }

        dispatcher.Invoke(action);
    }

    /// <summary>
    /// Versión asíncrona de <see cref="Invoke(Action)"/>. La tarea termina
    /// cuando la acción ya se ejecutó en el hilo de interfaz.
    /// </summary>
    public static Task InvokeAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        return dispatcher.InvokeAsync(action).Task;
    }
}
