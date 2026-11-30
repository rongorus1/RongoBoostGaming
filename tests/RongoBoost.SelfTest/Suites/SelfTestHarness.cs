using System.Reflection;

namespace RongoBoost.SelfTest;

/// <summary>
/// Descubre y ejecuta las suites marcadas con <see cref="SelfTestSuiteAttribute"/>.
/// Una sola pasada de reflexion, orden determinista y aislamiento de excepciones:
/// si una suite falla, se registra un FAIL y se continua con las demas.
/// </summary>
public static class SelfTestHarness
{
    private static readonly Type CheckSignature = typeof(Action<string, bool, string?>);

    /// <summary>
    /// Ejecuta todas las suites del ensamblado usando el <c>check</c> del SelfTest,
    /// de modo que el conteo y el formato de salida no cambian.
    /// </summary>
    /// <param name="assembly">Ensamblado donde buscar las suites.</param>
    /// <param name="check">Callback del SelfTest: (nombre, condiciones, detalle).</param>
    public static void RunAll(Assembly assembly, Action<string, bool, string?> check)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(check);

        var suites = new List<Type>();
        foreach (var tipo in assembly.GetTypes())
        {
            if (tipo.GetCustomAttribute<SelfTestSuiteAttribute>(inherit: false) is not null)
            {
                suites.Add(tipo);
            }
        }

        suites.Sort(static (izquierda, derecha) =>
            string.CompareOrdinal(izquierda.FullName, derecha.FullName));

        foreach (var suite in suites)
        {
            var nombre = suite.FullName ?? suite.Name;
            var run = suite.GetMethod(
                "Run",
                BindingFlags.Public | BindingFlags.Static,
                binder: null,
                types: new[] { CheckSignature },
                modifiers: null);

            if (run is null || run.ReturnType != typeof(void))
            {
                check(
                    $"{nombre}: contrato de suite valido",
                    false,
                    "Falta 'public static void Run(Action<string, bool, string?> check)'.");
                continue;
            }

            try
            {
                run.Invoke(null, new object?[] { check });
            }
            catch (TargetInvocationException excepcion) when (excepcion.InnerException is not null)
            {
                Reportar(nombre, excepcion.InnerException, check);
            }
            catch (Exception excepcion)
            {
                Reportar(nombre, excepcion, check);
            }
        }
    }

    private static void Reportar(string nombre, Exception excepcion, Action<string, bool, string?> check)
    {
        check(
            $"{nombre}: la suite termina sin excepciones",
            false,
            $"{excepcion.GetType().Name}: {excepcion.Message}");
    }
}
