using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OtimizadorJogos.Core;

public sealed record ModuloMemoria(ulong Bytes, int VelocidadeNominal, int VelocidadeAtual, string Fabricante, string Modelo, int TipoSmbios);

public sealed record PlacaVideo(string Nome, ulong Vram, int ResolucaoX, int ResolucaoY, int Hz);

/// <summary>Hardware e firmware do PC, lidos do Windows (somente leitura).</summary>
public sealed class DadosSistema
{
    public string Processador { get; init; } = "";

    public int Nucleos { get; init; }

    public int Threads { get; init; }

    public bool? VirtualizacaoFirmware { get; init; }

    public bool HypervisorPresente { get; init; }

    public IReadOnlyList<PlacaVideo> PlacasVideo { get; init; } = [];

    public IReadOnlyList<ModuloMemoria> Memorias { get; init; } = [];

    public string PlacaMaeFabricante { get; init; } = "";

    public string PlacaMaeModelo { get; init; } = "";

    public string BiosFabricante { get; init; } = "";

    public string BiosVersao { get; init; } = "";

    public DateTime? BiosData { get; init; }

    /// <summary>A placa de vídeo dedicada (NVIDIA, AMD Radeon RX, Intel Arc), ou a primeira que houver.</summary>
    public PlacaVideo? PlacaPrincipal =>
        PlacasVideo.FirstOrDefault(EhDedicada) ?? PlacasVideo.FirstOrDefault();

    /// <summary>A placa que está ligada ao monitor (tem resolução atual).</summary>
    public PlacaVideo? PlacaComMonitor =>
        PlacasVideo.Where(p => p.ResolucaoX > 0).OrderByDescending(EhDedicada).FirstOrDefault();

    public ulong MemoriaTotal => Memorias.Aggregate(0UL, (soma, m) => soma + m.Bytes);

    public int MemoriaVelocidadeAtual => Memorias.Count == 0 ? 0 : Memorias.Max(m => m.VelocidadeAtual);

    public string TipoMemoria => Memorias.FirstOrDefault()?.TipoSmbios switch
    {
        24 => "DDR3",
        26 => "DDR4",
        34 => "DDR5",
        _ => "",
    };

    public static bool EhDedicada(PlacaVideo placa) =>
        Regex.IsMatch(placa.Nome, @"GeForce|Quadro|RTX|GTX|Radeon\s*(RX|Pro)|Arc\b", RegexOptions.IgnoreCase);

    /// <summary>Lê o JSON produzido pelo <see cref="ScriptColeta"/>. Aceita campos faltando.</summary>
    public static DadosSistema DeJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        var cpu = Objeto(r, "Cpu");
        var placa = Objeto(r, "Placa");
        var bios = Objeto(r, "Bios");

        var vrams = Lista(r, "Vram")
            .Select(v => (Nome: Texto(v, "Nome"), Bytes: Numero(v, "Bytes")))
            .ToList();

        var placas = Lista(r, "Gpus")
            .Select(g =>
            {
                var nome = Texto(g, "Name").Trim();
                var vram = vrams.FirstOrDefault(v => v.Nome.Equals(nome, StringComparison.OrdinalIgnoreCase)).Bytes;
                if (vram == 0)
                {
                    vram = Numero(g, "AdapterRAM");
                }

                return new PlacaVideo(
                    nome,
                    vram,
                    (int)Numero(g, "CurrentHorizontalResolution"),
                    (int)Numero(g, "CurrentVerticalResolution"),
                    (int)Numero(g, "CurrentRefreshRate"));
            })
            .Where(p => p.Nome.Length > 0 && !p.Nome.Contains("Basic Display", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var memorias = Lista(r, "Memorias")
            .Select(m =>
            {
                var modelo = Texto(m, "PartNumber").Trim();
                var velocidade = (int)Numero(m, "Speed");
                var atual = (int)Numero(m, "ConfiguredClockSpeed");
                return new ModuloMemoria(
                    Numero(m, "Capacity"),
                    VelocidadeDoModelo(modelo) ?? 0,
                    atual > 0 ? atual : velocidade,
                    Texto(m, "Manufacturer").Trim(),
                    modelo,
                    (int)Numero(m, "SMBIOSMemoryType"));
            })
            .ToList();

        DateTime? dataBios = DateTime.TryParseExact(Texto(bios, "Data"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var d) ? d : null;

        return new DadosSistema
        {
            Processador = LimparNomeProcessador(Texto(cpu, "Name")),
            Nucleos = (int)Numero(cpu, "NumberOfCores"),
            Threads = (int)Numero(cpu, "NumberOfLogicalProcessors"),
            VirtualizacaoFirmware = Booleano(cpu, "VirtualizationFirmwareEnabled"),
            HypervisorPresente = Booleano(r, "HypervisorPresente") ?? false,
            PlacasVideo = placas,
            Memorias = memorias,
            PlacaMaeFabricante = Texto(placa, "Manufacturer").Trim(),
            PlacaMaeModelo = Texto(placa, "Product").Trim(),
            BiosFabricante = Texto(bios, "Manufacturer").Trim(),
            BiosVersao = Texto(bios, "SMBIOSBIOSVersion").Trim(),
            BiosData = dataBios,
        };
    }

    /// <summary>
    /// O Windows não informa a velocidade do perfil XMP. Muitos modelos de pente trazem a
    /// velocidade no nome (ex.: CMK16GX4M2B3200C16, F4-3200C16, KF432C16BB); quando dá, ela é lida daí.
    /// </summary>
    public static int? VelocidadeDoModelo(string modelo)
    {
        if (string.IsNullOrWhiteSpace(modelo))
        {
            return null;
        }

        var m = Regex.Match(modelo, @"(?<!\d)(2133|2400|2666|2800|2933|3000|3200|3333|3400|3466|3600|3733|3800|4000|4133|4266|4400|4600|4800|5200|5600|6000|6200|6400|6600|6800|7000|7200|7600|8000)(?!\d)");
        if (m.Success)
        {
            return int.Parse(m.Value, CultureInfo.InvariantCulture);
        }

        // Kingston Fury/HyperX (KF432C16..., KF560C36...) e Crucial Ballistix (BL8G32C16...)
        m = Regex.Match(modelo, @"^(?:KF[45]|KHX)(\d{2})C|^BL\d{1,2}G(\d{2})C", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var dezenas = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            var valor = int.Parse(dezenas, CultureInfo.InvariantCulture) * 100;
            return valor is >= 2133 and <= 8000 ? valor : null;
        }

        return null;
    }

    public static string LimparNomeProcessador(string nome)
    {
        var limpo = Regex.Replace(nome, @"\s+with\s+Radeon.*$|\(R\)|\(TM\)|\s+CPU\s+@.*$|\s+\d+-Core Processor$", "", RegexOptions.IgnoreCase);
        return Regex.Replace(limpo, @"\s{2,}", " ").Trim();
    }

    /// <summary>Script PowerShell (Windows PowerShell 5.1) que coleta os dados e imprime JSON.</summary>
    public const string ScriptColeta = """
        $ErrorActionPreference = 'SilentlyContinue'
        [Console]::OutputEncoding = [Text.Encoding]::UTF8
        $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1 Name, NumberOfCores, NumberOfLogicalProcessors, VirtualizationFirmwareEnabled
        $gpus = @(Get-CimInstance Win32_VideoController | Select-Object Name, AdapterRAM, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate)
        $mem = @(Get-CimInstance Win32_PhysicalMemory | Select-Object Capacity, Speed, ConfiguredClockSpeed, Manufacturer, PartNumber, SMBIOSMemoryType)
        $placa = Get-CimInstance Win32_BaseBoard | Select-Object -First 1 Manufacturer, Product
        $b = Get-CimInstance Win32_BIOS | Select-Object -First 1
        $bios = [pscustomobject]@{ Manufacturer = $b.Manufacturer; SMBIOSBIOSVersion = $b.SMBIOSBIOSVersion; Data = if ($b.ReleaseDate) { $b.ReleaseDate.ToString('yyyy-MM-dd') } else { '' } }
        $cs = Get-CimInstance Win32_ComputerSystem | Select-Object -First 1 HypervisorPresent
        $vram = @(Get-ChildItem 'HKLM:\SYSTEM\ControlSet001\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}' | ForEach-Object {
            $p = Get-ItemProperty $_.PSPath
            if ($p.DriverDesc) {
                $v = $p.'HardwareInformation.qwMemorySize'
                if ($v -is [byte[]]) { $v = [BitConverter]::ToUInt64($v, 0) }
                [pscustomobject]@{ Nome = $p.DriverDesc; Bytes = [uint64]$v }
            }
        })
        [pscustomobject]@{ Cpu = $cpu; Gpus = $gpus; Memorias = $mem; Placa = $placa; Bios = $bios; HypervisorPresente = [bool]$cs.HypervisorPresent; Vram = $vram } | ConvertTo-Json -Depth 4 -Compress
        """;

    /// <summary>Argumentos para rodar o <see cref="ScriptColeta"/> sem problemas de aspas.</summary>
    public static string ArgumentosColeta() =>
        "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand "
        + Convert.ToBase64String(Encoding.Unicode.GetBytes(ScriptColeta));

    // ------------------------------------------------------------ leitura tolerante de JSON

    private static JsonElement Objeto(JsonElement e, string nome)
    {
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v))
        {
            return v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().FirstOrDefault() : v;
        }

        return default;
    }

    private static IEnumerable<JsonElement> Lista(JsonElement e, string nome)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(nome, out var v))
        {
            return [];
        }

        return v.ValueKind switch
        {
            JsonValueKind.Array => v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).ToList(),
            JsonValueKind.Object => [v],
            _ => [],
        };
    }

    private static string Texto(JsonElement e, string nome) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? ""
            : "";

    private static ulong Numero(JsonElement e, string nome)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(nome, out var v))
        {
            return 0;
        }

        return v.ValueKind switch
        {
            JsonValueKind.Number when v.TryGetUInt64(out var u) => u,
            JsonValueKind.Number when v.TryGetDouble(out var dbl) && dbl > 0 => (ulong)dbl,
            JsonValueKind.String when ulong.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) => s,
            _ => 0,
        };
    }

    private static bool? Booleano(JsonElement e, string nome) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => null,
            }
            : null;
}
