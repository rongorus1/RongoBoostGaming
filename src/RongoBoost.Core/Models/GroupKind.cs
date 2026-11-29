namespace RongoBoost.Core.Models;

/// <summary>
/// Forma de actuar de un grupo sobre las rutas declaradas.
/// </summary>
public enum GroupKind
{
    /// <summary>Borra el contenido de cada carpeta, conservando la carpeta.</summary>
    FolderContents,

    /// <summary>Borra la carpeta completa (ruta incluida).</summary>
    FolderPath,

    /// <summary>Borra archivos concretos.</summary>
    File,

    /// <summary>Borra los elementos que casan con un patron dentro de una carpeta.</summary>
    Pattern,

    /// <summary>Papelera: el producto solo la mide, no la vacia.</summary>
    RecycleBin,

    /// <summary>Componente del sistema que exige una herramienta (p. ej. DISM).</summary>
    DeepComponent,

    /// <summary>
    /// Busca carpetas por nombre debajo de una ruta y las trata enteras
    /// (script: I-BuscaDir; p. ej. post-processing de NVIDIA).
    /// </summary>
    SearchDirectory,
}
