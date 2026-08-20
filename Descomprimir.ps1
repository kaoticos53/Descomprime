<#
.SYNOPSIS
    Script de descompresion recursiva inteligente para Windows usando 7-Zip.
.DESCRIPTION
    Este script busca archivos comprimidos (.zip, .rar, .7z, etc.) de forma recursiva.
    Comprueba el espacio libre en el disco de destino antes de extraer.
    Si el archivo comprimido contiene una unica carpeta raiz, se extrae directamente
    en el destino. De lo contrario, se crea una subcarpeta con el nombre del archivo.
    Al finalizar con exito, mueve el archivo (y sus partes) a una carpeta llamada 'done'.
.PARAMETER SourceDir
    Directorio de origen que se recorrera recursivamente. Por defecto es la carpeta actual.
.PARAMETER DestDir
    Directorio de destino donde se extraerán los archivos. Obligatorio.
.PARAMETER BufferMB
    Margen de espacio de seguridad adicional en MB a verificar en el disco destino. Por defecto 50MB.
#>

param (
    [string]$SourceDir = $PWD.Path,
    [string]$DestDir,
    [int]$BufferMB = 50,
    [int]$MaxThreads = [Environment]::ProcessorCount,
    [string[]]$PasswordList = @()
)

# --- CONFIGURACION Y PRERREQUISITOS ---
$ErrorActionPreference = "Stop"

# Buscar 7-Zip
$SevenZipPath = "C:\Program Files\7-Zip\7z.exe"
if (-not (Test-Path $SevenZipPath)) {
    $path7z = Get-Command 7z -ErrorAction SilentlyContinue
    if ($path7z) {
        $SevenZipPath = $path7z.Source
    } else {
        Write-Error "No se pudo encontrar 7z.exe en '$SevenZipPath' ni en el PATH de Windows. Por favor instala 7-Zip para continuar."
        exit 1
    }
}

# --- FUNCIONES AUXILIARES ---

# Determina si un archivo es una parte secundaria de un archivo dividido
function Is-SecondaryPart {
    param (
        [System.IO.FileInfo]$File
    )
    $ext = $File.Extension.ToLower()
    $name = $File.Name.ToLower()

    # 7z dividido: .7z.002, .7z.003... (el principal es .7z.001)
    if ($name -match '\.7z\.\d+$' -and -not $name.EndsWith('.7z.001')) {
        return $true
    }
    # rar dividido moderno: .part2.rar, .part02.rar... (el principal es .part1.rar o .part01.rar)
    if ($name -match '\.part(\d+)\.rar$') {
        $partNum = [int]$Matches[1]
        if ($partNum -ne 1) {
            return $true
        }
    }
    # rar dividido antiguo: .r00, .r01, .r02... (el principal es .rar)
    if ($ext -match '^\.r\d{2,}$') {
        return $true
    }
    # zip dividido: .z01, .z02... (el principal es .zip)
    if ($ext -match '^\.z\d{2,}$') {
        return $true
    }
    return $false
}

# Obtiene todas las partes asociadas a un archivo comprimido principal
function Get-ArchiveParts {
    param (
        [System.IO.FileInfo]$File
    )
    $parentDir = $File.Directory
    $name = $File.Name
    $parts = @($File)

    # Caso 1: .part1.rar o .part01.rar
    if ($name -match '^(.*)\.part\d+\.rar$') {
        $prefix = $Matches[1]
        $siblingFiles = Get-ChildItem -Path $parentDir.FullName -File
        foreach ($sibling in $siblingFiles) {
            if ($sibling.Name -match "^$([regex]::Escape($prefix))\.part\d+\.rar$") {
                if ($sibling.FullName -ne $File.FullName) {
                    $parts += $sibling
                }
            }
        }
    }
    # Caso 2: .7z.001
    elseif ($name -match '^(.*)\.7z\.001$') {
        $prefix = $Matches[1]
        $siblingFiles = Get-ChildItem -Path $parentDir.FullName -File
        foreach ($sibling in $siblingFiles) {
            if ($sibling.Name -match "^$([regex]::Escape($prefix))\.7z\.\d+$") {
                if ($sibling.FullName -ne $File.FullName) {
                    $parts += $sibling
                }
            }
        }
    }
    # Caso 3: .rar (partes antiguas .r00, .r01...)
    elseif ($File.Extension.ToLower() -eq ".rar") {
        $prefix = $File.BaseName
        $siblingFiles = Get-ChildItem -Path $parentDir.FullName -File
        foreach ($sibling in $siblingFiles) {
            $sibExt = $sibling.Extension.ToLower()
            if ($sibling.BaseName -eq $prefix -and $sibExt -match '^\.r\d{2,}$') {
                $parts += $sibling
            }
        }
    }
    # Caso 4: .zip (partes .z01, .z02...)
    elseif ($File.Extension.ToLower() -eq ".zip") {
        $prefix = $File.BaseName
        $siblingFiles = Get-ChildItem -Path $parentDir.FullName -File
        foreach ($sibling in $siblingFiles) {
            $sibExt = $sibling.Extension.ToLower()
            if ($sibling.BaseName -eq $prefix -and $sibExt -match '^\.z\d{2,}$') {
                $parts += $sibling
            }
        }
    }
    
    return $parts
}

# Obtiene el espacio libre disponible en bytes de la ruta destino
function Get-FreeSpace {
    param (
        [string]$Path
    )
    $absPath = [System.IO.Path]::GetFullPath($Path)
    
    if ($absPath.StartsWith("\\")) {
        try {
            $fso = New-Object -ComObject Scripting.FileSystemObject
            $folder = $fso.GetFolder($absPath)
            return $folder.Drive.FreeSpace
        } catch {
            Write-Warning "No se pudo determinar el espacio libre en la ruta de red: $absPath. Se continuara sin validar espacio."
            return [long]::MaxValue
        }
    } else {
        $root = [System.IO.Path]::GetPathRoot($absPath)
        try {
            $drive = New-Object System.IO.DriveInfo($root)
            if ($null -eq $drive.AvailableFreeSpace -or $drive.AvailableFreeSpace -eq "") {
                return [long]::MaxValue
            }
            return $drive.AvailableFreeSpace
        } catch {
            Write-Warning "No se pudo determinar el espacio libre para la unidad: $root. Se continuara sin validar espacio."
            return [long]::MaxValue
        }
    }
}

# Devuelve el nombre base limpio del comprimido (remueve .part1 de los archivos multipart)
function Get-CleanArchiveBaseName {
    param (
        [System.IO.FileInfo]$File
    )
    $name = $File.Name
    if ($name -match '^(.*)\.part\d+\.rar$') {
        return $Matches[1]
    }
    if ($name -match '^(.*)\.7z\.001$') {
        return $Matches[1]
    }
    return $File.BaseName
}

# Obtiene un nombre de directorio unico agregando un sufijo numerico si ya existe
function Get-UniqueDirectoryName {
    param (
        [string]$BaseDir,
        [string]$PreferredName
    )
    $targetPath = Join-Path $BaseDir $PreferredName
    if (-not (Test-Path $targetPath)) {
        return $PreferredName
    }
    
    $counter = 1
    $uniqueName = "${PreferredName}_$counter"
    while (Test-Path (Join-Path $BaseDir $uniqueName)) {
        $counter++
        $uniqueName = "${PreferredName}_$counter"
    }
    return $uniqueName
}

# Mueve de forma robusta el contenido de un directorio a otro usando operaciones de archivo individuales
function Move-DirectoryContent {
    param (
        [string]$Source,
        [string]$Destination
    )
    if (-not (Test-Path $Destination)) {
        New-Item -ItemType Directory -Path $Destination -Force | Out-Null
    }
    
    $items = Get-ChildItem -Path $Source
    foreach ($item in $items) {
        $target = Join-Path $Destination $item.Name
        if ($item.PSIsContainer) {
            Move-DirectoryContent -Source $item.FullName -Destination $target
        } else {
            if (Test-Path $target) {
                [System.IO.File]::Delete($target)
            }
            [System.IO.File]::Move($item.FullName, $target)
        }
    }
    [System.IO.Directory]::Delete($Source, $true)
}

# Ejecuta 7-Zip para listar los archivos contenidos en el comprimido
function Get-ArchiveItems {
    param (
        [string]$ArchivePath
    )
    # Ejecutar 7z l -slt
    $pinfo = New-Object System.Diagnostics.ProcessStartInfo
    $pinfo.FileName = $SevenZipPath
    $pinfo.Arguments = 'l -slt "{0}"' -f $ArchivePath
    $pinfo.RedirectStandardOutput = $true
    $pinfo.UseShellExecute = $false
    $pinfo.CreateNoWindow = $true

    $process = New-Object System.Diagnostics.Process
    $process.StartInfo = $pinfo
    $process.Start() | Out-Null
    $output = $process.StandardOutput.ReadToEnd()
    $process.WaitForExit()

    if ($process.ExitCode -ne 0) {
        throw "7-Zip devolvio codigo de error $($process.ExitCode) al leer el archivo '$ArchivePath'."
    }

    # Separar la salida en lineas
    $lines = $output -split "`r?`n"
    $items = @()
    $currentItem = $null
    $inList = $false

    foreach ($line in $lines) {
        $trimmed = $line.Trim()
        if ($trimmed -eq "----------") {
            $inList = $true
            continue
        }

        if (-not $inList) { continue }

        if ($trimmed -like "Path =*") {
            if ($currentItem -ne $null -and $currentItem.Count -gt 0) {
                $items += $currentItem
            }
            $currentItem = @{}
        }

        if ($currentItem -ne $null -and $trimmed -match '^([^=]+)\s*=\s*(.*)$') {
            $key = $Matches[1].Trim()
            $val = $Matches[2].Trim()
            $currentItem[$key] = $val
        }
    }
    if ($currentItem -ne $null -and $currentItem.Count -gt 0) {
        $items += $currentItem
    }

    return $items
}

# Analiza la estructura de archivos dentro del comprimido
# Retorna el nombre de la carpeta raiz si hay exactamente una sola carpeta raiz.
# Retorna $null si hay multiples elementos raiz o si el unico elemento raiz es un archivo.
function Get-ArchiveRootStructure {
    param (
        $Items
    )
    if ($Items.Count -eq 0) {
        return $null
    }

    $rootNames = @()
    foreach ($item in $Items) {
        $path = $item["Path"]
        if ([string]::IsNullOrEmpty($path)) { continue }

        # Normalizar separadores a barra diagonal
        $normalizedPath = $path.Replace("\", "/")
        $parts = $normalizedPath.Split("/")
        $rootNames += $parts[0]
    }

    $uniqueRoots = @($rootNames | Select-Object -Unique)
    if ($uniqueRoots.Count -ne 1) {
        return $null # Multiples elementos en la raiz
    }

    $singleRoot = $uniqueRoots[0]

    # Verificar si es una carpeta
    $isFolder = $false
    foreach ($item in $Items) {
        $path = $item["Path"]
        if ([string]::IsNullOrEmpty($path)) { continue }
        $normalizedPath = $path.Replace("\", "/")

        # Si el elemento en si es un directorio con el nombre de la raiz
        if ($normalizedPath -eq $singleRoot -and $item["Folder"] -eq "+") {
            $isFolder = $true
            break
        }
        # O si hay archivos dentro de ese nombre raiz (ej: "A/archivo.txt")
        if ($normalizedPath.StartsWith($singleRoot + "/")) {
            $isFolder = $true
            break
        }
    }

    if ($isFolder) {
        return $singleRoot
    }
    return $null
}

# --- VALIDACION DE PARAMETROS ---

if ([string]::IsNullOrEmpty($DestDir)) {
    $DestDir = Read-Host "Por favor, introduce la ruta del directorio de destino"
}

if ([string]::IsNullOrEmpty($DestDir)) {
    Write-Error "El directorio de destino no puede estar vacio."
    exit 1
}

# Asegurar rutas absolutas
$SourceDir = [System.IO.Path]::GetFullPath($SourceDir)
$DestDir = [System.IO.Path]::GetFullPath($DestDir)

if (-not (Test-Path $SourceDir -PathType Container)) {
    Write-Error "El directorio de origen '$SourceDir' no existe o no es una carpeta."
    exit 1
}

# Crear destino si no existe
if (-not (Test-Path $DestDir)) {
    Write-Host "Creando el directorio de destino: $DestDir" -ForegroundColor Cyan
    New-Item -ItemType Directory -Path $DestDir -Force | Out-Null
}

Write-Host "=============================================" -ForegroundColor Green
Write-Host "  INICIANDO PROCESO DE DESCOMPRESION" -ForegroundColor Green
Write-Host "  Origen:  $SourceDir" -ForegroundColor White
Write-Host "  Destino: $DestDir" -ForegroundColor White
Write-Host "=============================================" -ForegroundColor Green

# --- BUSQUEDA Y PROCESAMIENTO ---

$archiveExtensions = @(".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2")

# Obtener archivos elegibles
$allFiles = Get-ChildItem -Path $SourceDir -File -Recurse
$eligibleArchives = @()

foreach ($file in $allFiles) {
    $ext = $file.Extension.ToLower()
    
    # Comprobar si el archivo está en alguna subcarpeta llamada 'done'
    $isInDone = $false
    $parent = $file.Directory
    while ($parent -ne $null) {
        if ($parent.Name -eq "done") {
            $isInDone = $true
            break
        }
        $parent = $parent.Parent
    }
    
    if ($isInDone) {
        continue
    }

    # El archivo es elegible si tiene una extensión permitida o es la primera parte de un 7z dividido (.7z.001)
    $isFirstVolume = $file.Name -match '\.7z\.001$'
    
    if (($archiveExtensions -contains $ext -or $isFirstVolume) -and -not (Is-SecondaryPart $file)) {
        $eligibleArchives += $file
    }
}

if ($eligibleArchives.Count -eq 0) {
    Write-Host "No se encontraron archivos comprimidos para procesar." -ForegroundColor Yellow
    exit 0
}

Write-Host "Se encontraron $($eligibleArchives.Count) archivos comprimidos principales a procesar." -ForegroundColor Cyan

foreach ($archive in $eligibleArchives) {
    Write-Host "`nProcesando: $($archive.FullName)" -ForegroundColor Cyan
    
    # 1. Obtener partes asociadas
    $parts = Get-ArchiveParts $archive
    if ($parts.Count -gt 1) {
        Write-Host "  Detectado archivo multi-parte. Partes encontradas ($($parts.Count)):" -ForegroundColor DarkGray
        foreach ($part in $parts) {
            Write-Host "    - $($part.Name)" -ForegroundColor DarkGray
        }
    }

    # 2. Analizar el contenido del archivo con 7-Zip
    try {
        $items = Get-ArchiveItems $archive.FullName
    } catch {
        Write-Host "  [ERROR] No se pudo leer el archivo: $_" -ForegroundColor Red
        continue
    }

    # 3. Calcular tamano uncompressed total
    $totalUncompressedBytes = 0
    foreach ($item in $items) {
        if ($item.ContainsKey("Size") -and $item["Folder"] -ne "+") {
            $itemSize = 0
            if ([long]::TryParse($item["Size"], [ref]$itemSize)) {
                $totalUncompressedBytes += $itemSize
            }
        }
    }

    $requiredSpaceBytes = $totalUncompressedBytes + ([long]$BufferMB * 1024 * 1024)
    $freeSpaceBytes = Get-FreeSpace $DestDir

    $sizeText = ""
    if ($totalUncompressedBytes -ge 1GB) {
        $sizeText = "$([Math]::Round($totalUncompressedBytes / 1GB, 2)) GB"
    } elseif ($totalUncompressedBytes -ge 1MB) {
        $sizeText = "$([Math]::Round($totalUncompressedBytes / 1MB, 2)) MB"
    } elseif ($totalUncompressedBytes -ge 1KB) {
        $sizeText = "$([Math]::Round($totalUncompressedBytes / 1KB, 2)) KB"
    } else {
        $sizeText = "$totalUncompressedBytes Bytes"
    }

    $freeSpaceMB = [Math]::Round($freeSpaceBytes / 1MB, 2)

    Write-Host "  Contenido: $($items.Count) elementos ($sizeText aprox. descomprimidos)" -ForegroundColor Gray
    Write-Host "  Espacio libre en destino: $freeSpaceMB MB" -ForegroundColor Gray

    # 4. Comprobar espacio en disco
    if ($freeSpaceBytes -lt $requiredSpaceBytes) {
        Write-Host "  [CRITICO] Espacio en disco insuficiente en el destino." -ForegroundColor Red
        Write-Host "  Requerido (incluyendo buffer de $BufferMB MB): $([Math]::Round($requiredSpaceBytes / 1MB, 2)) MB" -ForegroundColor Red
        Write-Host "  Disponible: $freeSpaceMB MB" -ForegroundColor Red
        Write-Host "  La ejecucion se detiene para evitar errores." -ForegroundColor Red
        Write-Host "=============================================" -ForegroundColor Red
        exit 1
    }

    # 5. Determinar nombres de destino y extraer temporalmente
    $cleanBaseName = Get-CleanArchiveBaseName $archive
    $singleRootFolder = Get-ArchiveRootStructure $items
    
    # Crear un directorio temporal unico en la carpeta destino
    $tempDirName = "temp_extract_$([guid]::NewGuid().Guid)"
    $tempExtractDir = Join-Path $DestDir $tempDirName
    New-Item -ItemType Directory -Path $tempExtractDir -Force | Out-Null

    # 6. Ejecutar extraccion con 7z en el directorio temporal (con soporte para contraseñas)
    Write-Host "  Extrayendo..." -ForegroundColor Gray
    
    $candidates = @($null)
    if ($PasswordList -ne $null -and $PasswordList.Count -gt 0) {
        $candidates += $PasswordList
    }

    $successfulPassword = $null
    $extractionSuccess = $false
    $duration = 0

    foreach ($pwd in $candidates) {
        if (Test-Path $tempExtractDir) {
            [System.IO.Directory]::Delete($tempExtractDir, $true)
        }
        New-Item -ItemType Directory -Path $tempExtractDir -Force | Out-Null

        $pinfo = New-Object System.Diagnostics.ProcessStartInfo
        $pinfo.FileName = $SevenZipPath
        if ($pwd -ne $null) {
            $escapedPwd = $pwd.Replace('"', '\"')
            $pinfo.Arguments = 'x "{0}" -o"{1}" -p"{2}" -y' -f $archive.FullName, $tempExtractDir, $escapedPwd
        } else {
            $pinfo.Arguments = 'x "{0}" -o"{1}" -y' -f $archive.FullName, $tempExtractDir
        }
        $pinfo.RedirectStandardOutput = $true
        $pinfo.UseShellExecute = $false
        $pinfo.CreateNoWindow = $true

        $process = New-Object System.Diagnostics.Process
        $process.StartInfo = $pinfo
        
        $startTime = Get-Date
        $process.Start() | Out-Null
        $process.WaitForExit()
        $endTime = Get-Date

        if ($process.ExitCode -eq 0) {
            $successfulPassword = $pwd
            $extractionSuccess = $true
            $duration = [Math]::Round(($endTime - $startTime).TotalSeconds, 2)
            break
        }
    }
    
    if ($extractionSuccess) {
        if ($successfulPassword -ne $null) {
            Write-Host "  [EXITO] Extraccion completada en $duration seg. [Contraseña: '$successfulPassword']" -ForegroundColor Green
        } else {
            Write-Host "  [EXITO] Extraccion completada con exito en $duration segundos." -ForegroundColor Green
        }
        
        # 7. Mover el contenido temporal a su destino definitivo renombrando si ya existe
        if ($singleRootFolder -ne $null) {
            # Estructura de carpeta raiz unica (ej: temp_extract/my_root)
            $extractedSourceDir = Join-Path $tempExtractDir $singleRootFolder
            
            # Obtener un nombre unico para esa carpeta en DestDir
            $uniqueName = Get-UniqueDirectoryName -BaseDir $DestDir -PreferredName $singleRootFolder
            $finalDestDir = Join-Path $DestDir $uniqueName
            
            if ($uniqueName -ne $singleRootFolder) {
                Write-Host "  [RENOMBRADO] La carpeta '$singleRootFolder' ya existe. Renombrando a '$uniqueName'." -ForegroundColor Yellow
            } else {
                Write-Host "  Estructura: Usando la carpeta raiz '$singleRootFolder'." -ForegroundColor DarkYellow
            }
            
            # Mover la carpeta extraida al destino final
            Move-DirectoryContent -Source $extractedSourceDir -Destination $finalDestDir
            
            # Limpiar la carpeta temporal vacia
            [System.IO.Directory]::Delete($tempExtractDir, $true)
        } else {
            # Multiples elementos en la raiz
            $uniqueName = Get-UniqueDirectoryName -BaseDir $DestDir -PreferredName $cleanBaseName
            $finalDestDir = Join-Path $DestDir $uniqueName
            
            if ($uniqueName -ne $cleanBaseName) {
                Write-Host "  [RENOMBRADO] La carpeta '$cleanBaseName' ya existe. Renombrando a '$uniqueName'." -ForegroundColor Yellow
            } else {
                Write-Host "  Estructura: Creando la carpeta '$cleanBaseName'." -ForegroundColor DarkYellow
            }
            
            # Mover la carpeta temporal completa al destino final con su nuevo nombre
            Move-DirectoryContent -Source $tempExtractDir -Destination $finalDestDir
        }
        
        # 8. Mover a la carpeta 'done' local
        $doneFolder = Join-Path $archive.DirectoryName "done"
        if (-not (Test-Path $doneFolder)) {
            New-Item -ItemType Directory -Path $doneFolder -Force | Out-Null
        }
        
        foreach ($part in $parts) {
            $destPartPath = Join-Path $doneFolder $part.Name
            
            # En caso de que ya exista un archivo homonimo en 'done', se elimina/sobreescribe para evitar colisiones
            if (Test-Path $destPartPath) {
                [System.IO.File]::Delete($destPartPath)
            }
            
            Write-Host "  Moviendo '$($part.Name)' a 'done'..." -ForegroundColor DarkGray
            [System.IO.File]::Move($part.FullName, $destPartPath)
        }
    } else {
        if ($PasswordList.Count -gt 0) {
            Write-Host "  [ERROR CONTRASEÑA] El archivo requiere contraseña y no se encontró ninguna clave válida ($($PasswordList.Count) probadas)." -ForegroundColor Red
        } else {
            Write-Host "  [ERROR] La extraccion fallo. El archivo podria requerir contrasena o estar corrupto." -ForegroundColor Red
        }
        # Limpiar carpeta temporal si la extraccion fallo
        if (Test-Path $tempExtractDir) {
            [System.IO.Directory]::Delete($tempExtractDir, $true)
        }
    }
}

Write-Host "`n=============================================" -ForegroundColor Green
Write-Host "  PROCESO COMPLETADO" -ForegroundColor Green
Write-Host "=============================================" -ForegroundColor Green
