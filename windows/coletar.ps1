# Lê os logs do Windows (somente leitura) e devolve um JSON com tudo o que o painel usa.
# Roda dentro do PorQueDesligou.exe. Nada é enviado para a internet nem alterado no sistema.
param([int]$Dias = 90)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$LIMITE = 4000
$avisos = New-Object System.Collections.ArrayList

$admin = $false
try {
    $quem = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    $admin = $quem.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
} catch { }

# O programa lê estas mensagens ("porcentagem|texto") para mover a barra de carregamento
function Passo([int]$Pct, [string]$Texto) {
    Write-Information "$Pct|$Texto" -InformationAction Continue
}

function Tentar([scriptblock]$Bloco, $Padrao = $null) {
    try { & $Bloco } catch { $Padrao }
}

function EmMs($Data) {
    if ($null -eq $Data) { return $null }
    return ([DateTimeOffset]$Data).ToUnixTimeMilliseconds()
}

# Consulta que diferencia "não há eventos" (normal) de "não consegui ler" (vira aviso)
function Buscar([string]$Nome, [hashtable]$Parametros, [int]$Max = $LIMITE) {
    try {
        $achados = @(Get-WinEvent @Parametros -MaxEvents $Max -ErrorAction Stop)
        if ($Max -ge $LIMITE -and $achados.Count -ge $Max) {
            $desde = $achados[-1].TimeCreated.ToString('dd/MM/yyyy')
            [void]$avisos.Add("${Nome}: há eventos demais; só os $Max mais recentes foram lidos (desde $desde).")
        }
        return $achados
    } catch {
        if ($_.FullyQualifiedErrorId -notlike 'NoMatchingEventsFound*') {
            [void]$avisos.Add("${Nome}: não foi possível ler. $($_.Exception.Message)")
        }
        return @()
    }
}

function Converter($Evento) {
    $dados = [ordered]@{}
    try {
        $xml = [xml]$Evento.ToXml()
        $n = 0
        foreach ($no in $xml.GetElementsByTagName('Data')) {
            $chave = $no.GetAttribute('Name')
            if (-not $chave) { $chave = "p$n" }
            $valor = [string]$no.InnerText
            if ($valor.Length -gt 600) { $valor = $valor.Substring(0, 600) }
            $dados[$chave] = $valor
            $n++
        }
    } catch { }
    $texto = ''
    try { $texto = [string]$Evento.Message } catch { }
    if (-not $texto) { $texto = (@($dados.Values) -join ' | ') }
    if ($texto.Length -gt 1200) { $texto = $texto.Substring(0, 1200) + '...' }
    return [ordered]@{
        r     = [long]$Evento.RecordId
        log   = [string]$Evento.LogName
        prov  = [string]$Evento.ProviderName
        ev    = [int]$Evento.Id
        nivel = [int]$Evento.Level
        t     = EmMs $Evento.TimeCreated
        msg   = $texto
        d     = $dados
    }
}

$inicio = (Get-Date).AddDays(-$Dias)

# --- 1. Eventos ---
Passo 4 'Lendo erros e avisos do sistema'
$brutos = New-Object System.Collections.ArrayList
Buscar 'Erros do sistema' @{ FilterHashtable = @{ LogName = 'System'; Level = @(1, 2, 3); StartTime = $inicio } } |
    ForEach-Object { [void]$brutos.Add($_) }

Passo 18 'Lendo o histórico de ligar e desligar'
$idsEnergia = @(12, 27, 41, 42, 86, 1001, 1074, 6008, 1101, 1102, 1201, 1202)
$provEnergia = @(
    'Microsoft-Windows-Kernel-General', 'Microsoft-Windows-Kernel-Boot', 'Microsoft-Windows-Kernel-Power',
    'Microsoft-Windows-WER-SystemErrorReporting', 'User32', 'EventLog', 'Microsoft-Windows-MemoryDiagnostics-Results'
)
Buscar 'Histórico de energia' @{ FilterHashtable = @{ LogName = 'System'; Id = $idsEnergia; StartTime = $inicio } } |
    Where-Object { $provEnergia -contains $_.ProviderName } |
    ForEach-Object { [void]$brutos.Add($_) }

Passo 28 'Procurando programas que travaram'
Buscar 'Erros de programas' @{ FilterHashtable = @{ LogName = 'Application'; Id = @(1000, 1002, 1026); Level = 2; StartTime = $inicio } } |
    ForEach-Object { [void]$brutos.Add($_) }
$janela = [long]$Dias * 86400000
$xpath = "*[System[Provider[@Name='Windows Error Reporting'] and TimeCreated[timediff(@SystemTime) <= $janela]] and EventData[Data='LiveKernelEvent']]"
Buscar 'Falhas de hardware recuperadas' @{ LogName = 'Application'; FilterXPath = $xpath } |
    ForEach-Object { [void]$brutos.Add($_) }

# Remove repetidos (as duas consultas do log System se sobrepõem)
$vistos = @{}
$unicos = New-Object System.Collections.ArrayList
foreach ($e in $brutos) {
    $chave = "$($e.LogName)|$($e.RecordId)"
    if (-not $vistos.ContainsKey($chave)) { $vistos[$chave] = $true; [void]$unicos.Add($e) }
}

# --- 2. Para cada queda: quando o PC religou e qual o último sinal de vida antes disso ---
# O evento 41 só é gravado quando o PC volta, por isso a hora dele NÃO é a hora da queda.
$boots = @($unicos | Where-Object { $_.ProviderName -eq 'Microsoft-Windows-Kernel-General' -and $_.Id -eq 12 } | Sort-Object TimeCreated)
$anomalos = @($unicos | Where-Object {
    ($_.ProviderName -eq 'Microsoft-Windows-Kernel-Power' -and $_.Id -eq 41) -or
    ($_.ProviderName -eq 'EventLog' -and $_.Id -eq 6008) -or
    ($_.ProviderName -eq 'Microsoft-Windows-WER-SystemErrorReporting' -and $_.Id -eq 1001)
} | Sort-Object TimeCreated)

Passo 40 'Calculando a hora de cada queda'
$grupos = [ordered]@{}
foreach ($a in $anomalos) {
    $hora = $a.TimeCreated
    # tolerância de 5 s: eventos de início podem ter horários levemente fora de ordem
    $boot = $boots | Where-Object { $_.TimeCreated -le $hora.AddSeconds(5) } | Select-Object -Last 1
    $quandoBoot = $null
    if ($boot) { $quandoBoot = $boot.TimeCreated }
    else {
        foreach ($g in $grupos.Values) {
            if ([math]::Abs(($hora - $g.boot).TotalMinutes) -le 10) { $quandoBoot = $g.boot }
        }
        if (-not $quandoBoot) { $quandoBoot = $hora }
    }
    $k = [string]$quandoBoot.Ticks
    if (-not $grupos.Contains($k)) { $grupos[$k] = @{ boot = $quandoBoot; regs = @(); ultimo = $null } }
    $grupos[$k].regs += [long]$a.RecordId

    if ($a.Id -eq 6008) {
        # As propriedades 0 e 1 são hora e data, com marcas invisíveis de direção de texto
        $lida = Tentar {
            $h = ([string]$a.Properties[0].Value) -replace '[\u200e\u200f]', ''
            $dt = ([string]$a.Properties[1].Value) -replace '[\u200e\u200f]', ''
            [datetime]::Parse("$dt $h", [Globalization.CultureInfo]::CurrentCulture)
        }
        if ($lida -and $lida -le $quandoBoot -and $lida -gt $quandoBoot.AddDays(-60)) { $grupos[$k].ultimo = $lida }
    }
}

$quedas = New-Object System.Collections.ArrayList
foreach ($g in $grupos.Values) {
    $ant = @(Buscar 'Último sinal antes da queda' @{ FilterHashtable = @{ LogName = 'System'; EndTime = $g.boot.AddSeconds(-2) } } 1)
    if ($ant.Count -gt 0 -and ($null -eq $g.ultimo -or $ant[0].TimeCreated -gt $g.ultimo)) { $g.ultimo = $ant[0].TimeCreated }
    [void]$quedas.Add([ordered]@{ boot = EmMs $g.boot; ultimo = EmMs $g.ultimo; regs = @($g.regs) })
}

$eventos = New-Object System.Collections.ArrayList
$feitos = 0
foreach ($e in $unicos) {
    if ($feitos % 50 -eq 0) { Passo (48 + [int](36 * $feitos / [math]::Max(1, $unicos.Count))) 'Interpretando os registros' }
    [void]$eventos.Add((Converter $e))
    $feitos++
}

$maisAntigo = Tentar { (Get-WinEvent -LogName System -Oldest -MaxEvents 1 -ErrorAction Stop).TimeCreated }

# --- 3. Retrato do computador ---
Passo 84 'Verificando peças e discos'
$so    = Tentar { Get-CimInstance Win32_OperatingSystem }
$pc    = Tentar { Get-CimInstance Win32_ComputerSystem }
$bios  = Tentar { Get-CimInstance Win32_BIOS }
$placa = Tentar { Get-CimInstance Win32_BaseBoard }
$cpu   = Tentar { @(Get-CimInstance Win32_Processor)[0] }
$bat   = @(Tentar { Get-CimInstance Win32_Battery } @())
$crash = Tentar { Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\CrashControl' }
$rapida = Tentar { (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power').HiberbootEnabled }

$videos = @(Tentar { Get-CimInstance Win32_VideoController | ForEach-Object {
    [ordered]@{ nome = [string]$_.Name; driver = [string]$_.DriverVersion; data = EmMs $_.DriverDate } } } @())
$memorias = @(Tentar { Get-CimInstance Win32_PhysicalMemory | ForEach-Object {
    [ordered]@{ gb = [math]::Round($_.Capacity / 1GB); marca = ([string]$_.Manufacturer).Trim(); modelo = ([string]$_.PartNumber).Trim()
                mhz = [string]$_.ConfiguredClockSpeed; slot = [string]$_.DeviceLocator } } } @())
$defeituosos = @(Tentar { Get-CimInstance Win32_PnPEntity -Filter 'ConfigManagerErrorCode <> 0 AND ConfigManagerErrorCode <> 22 AND ConfigManagerErrorCode <> 45' |
    ForEach-Object { [ordered]@{ nome = [string]$_.Name; codigo = [int]$_.ConfigManagerErrorCode } } } @())
$discos = @(Tentar { Get-PhysicalDisk | ForEach-Object {
    $d = $_
    $c = Tentar { $d | Get-StorageReliabilityCounter }
    $o = [ordered]@{ nome = [string]$d.FriendlyName; tipo = [string]$d.MediaType; saude = [string]$d.HealthStatus
                     gb = [math]::Round($d.Size / 1GB); numero = [string]$d.DeviceId
                     temp = $null; desgaste = $null; erros = $null; horas = $null }
    if ($c) { $o.temp = $c.Temperature; $o.desgaste = $c.Wear; $o.erros = $c.ReadErrorsUncorrected; $o.horas = $c.PowerOnHours }
    $o } } @())

$pastaDump = Join-Path ([string]$env:SystemRoot) 'Minidump'
$dumps = @(Tentar { Get-ChildItem $pastaDump -Filter *.dmp | Sort-Object LastWriteTime -Descending | Select-Object -First 20 |
    ForEach-Object { [ordered]@{ nome = [string]$_.FullName; t = EmMs $_.LastWriteTime } } } @())

$resultado = [ordered]@{
    geradoEm = EmMs (Get-Date)
    dias = $Dias
    inicio = EmMs $inicio
    maisAntigo = EmMs $maisAntigo
    admin = $admin
    avisos = @($avisos)
    quedas = @($quedas)
    eventos = @($eventos)
    pc = [ordered]@{
        windows = "$($so.Caption) (compilação $($so.BuildNumber))"
        ligadoDesde = EmMs $so.LastBootUpTime
        modelo = "$($pc.Manufacturer) $($pc.Model)"
        notebook = (($pc.PCSystemType -eq 2) -or ($bat.Count -gt 0))
        placa = "$($placa.Manufacturer) $($placa.Product)"
        bios = [string]$bios.SMBIOSBIOSVersion
        biosData = EmMs $bios.ReleaseDate
        cpu = [string]$cpu.Name
        videos = $videos; memorias = $memorias; discos = $discos
        defeituosos = $defeituosos; dumps = $dumps
        dumpLigado = $crash.CrashDumpEnabled
        reinicioAuto = $crash.AutoReboot
        inicializacaoRapida = $rapida
    }
}

Passo 96 'Montando o relatório'
(ConvertTo-Json $resultado -Depth 8 -Compress).Replace('<', '\u003c')
