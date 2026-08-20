# GEMINI.md - Reglas y Directrices de Contexto

## 1. Optimización Estricta de Contexto y Tokens

- **Persistencia**: Al inicio de cada sesión, consulta `.antigravity/knowledge/repo_architecture.md` y la base de datos MCP local antes de escanear archivos. Actualiza la memoria MCP con cada cambio arquitectónico importante.
- **Optimización de tokens**: No leas archivos de código fuente completos de forma preventiva. Utiliza primero las herramientas del servidor MCP (memoria/búsqueda rápida) para ubicar funciones, clases o líneas exactas antes de abrir un archivo.
- **Acceso Granular**: Especifica siempre rangos de líneas (`StartLine`, `EndLine`) para inspeccionar fragmentos acotados de código en lugar de volcar ficheros completos en el contexto.
- **Búsqueda Eficiente**: Utiliza herramientas de búsqueda por patrones e índices (ripgrep / grep_search) para localizar referencias y definiciones precisas.

---

## 2. Pila Tecnológica del Proyecto

- **Lenguaje y Runtime**: .NET 10.0 (`net10.0-windows`), C# 13
- **Framework UI**: Windows Forms (`<UseWindowsForms>true</UseWindowsForms>`)
- **Librería de Compresión**: `SharpCompress` (v0.50.4+)
- **Scripting CLI**: PowerShell 5.1+ con 7-Zip (`7z.exe`)
- **Instalador**: Inno Setup 6 (`ISCC.exe`)

---

## 3. Normativa de Negocio y Flujo

1. **No Destructivo**: Nunca eliminar archivos comprimidos originales; siempre mover a `done/`.
2. **Archivos Multi-Volumen**: Nunca descomprimir desde partes secundarias (`.part02.rar`, `.7z.002`), solo desde la parte principal.
3. **Control de Espacio**: Verificar espacio libre con `GetDiskFreeSpaceEx` (+ buffer de seguridad) y pausar si es insuficiente para permitir liberar disco.
