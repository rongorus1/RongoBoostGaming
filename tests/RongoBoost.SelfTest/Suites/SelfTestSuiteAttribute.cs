namespace RongoBoost.SelfTest;

/// <summary>
/// Marca una clase como suite del SelfTest. El descubrimiento lo hace
/// <see cref="SelfTestHarness"/>: cada tipo publico con este atributo se ejecuta
/// una sola vez, en orden alfabetico por nombre completo.
/// Contrato obligatorio: <c>public static void Run(Action&lt;string, bool, string?&gt; check)</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class SelfTestSuiteAttribute : Attribute
{
}
