using System.Globalization;
using System.Text.RegularExpressions;

namespace OtimizadorJogos.Core;

/// <summary>Ordem = gravidade (o que precisa de atenção aparece primeiro).</summary>
public enum EstadoDiagnostico
{
    Atencao,
    Verificar,
    Ok,
    Info,
    NaoSeAplica,
}

public enum FabricantePlaca
{
    ASUS,
    MSI,
    Gigabyte,
    ASRock,
    Outro,
}

/// <summary>Informações de firmware que não vêm do CIM. null = não foi possível saber.</summary>
public sealed record InfoFirmware(bool? Uefi, bool? SecureBoot, int? Bar1MiB);

public sealed class ItemDiagnostico
{
    private readonly Func<FabricantePlaca, IReadOnlyList<string>>? _passos;

    public ItemDiagnostico(string id, EstadoDiagnostico estado, string titulo, string detalhe,
        Func<FabricantePlaca, IReadOnlyList<string>>? passos = null)
    {
        Id = id;
        Estado = estado;
        Titulo = titulo;
        Detalhe = detalhe;
        _passos = passos;
    }

    public string Id { get; }

    public EstadoDiagnostico Estado { get; }

    public string Titulo { get; }

    public string Detalhe { get; }

    public bool TemPassos => _passos is not null;

    public IReadOnlyList<string> PassosPara(FabricantePlaca fabricante) => _passos?.Invoke(fabricante) ?? [];
}

/// <summary>
/// Diagnóstico da BIOS. Só LÊ informações e devolve recomendações com o passo a passo;
/// nenhuma configuração da BIOS é alterada pelo programa.
/// </summary>
public static partial class DiagnosticoBios
{
    public const string PassoReiniciar = "Clique em \"Reiniciar na BIOS\". O PC reinicia e abre direto a tela da BIOS.";
    public const string PassoSalvar = "Aperte F10 para salvar e confirme. O PC reinicia no Windows.";

    public static FabricantePlaca DetectarFabricante(string fabricante)
    {
        var f = fabricante.ToUpperInvariant();
        if (f.Contains("ASUS"))
        {
            return FabricantePlaca.ASUS;
        }

        if (f.Contains("MICRO-STAR") || Regex.IsMatch(f, @"\bMSI\b"))
        {
            return FabricantePlaca.MSI;
        }

        if (f.Contains("GIGABYTE"))
        {
            return FabricantePlaca.Gigabyte;
        }

        return f.Contains("ASROCK") ? FabricantePlaca.ASRock : FabricantePlaca.Outro;
    }

    /// <summary>Placas que suportam Resizable BAR: RTX 30 em diante, Radeon RX 6000 em diante e Intel Arc.</summary>
    public static bool SuportaResizableBar(string placaVideo) =>
        Regex.IsMatch(placaVideo, @"RTX\s*(A\d{3,4}|[3-9]\d{2,3})|Radeon\s*RX\s*[6-9]\d{3}|Arc\b", RegexOptions.IgnoreCase);

    public static int? LerBar1(string saidaNvidiaSmi)
    {
        var m = Regex.Match(saidaNvidiaSmi, @"BAR1 Memory Usage[\s\S]*?Total\s*:\s*(\d+)\s*MiB");
        return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    public static IReadOnlyList<ItemDiagnostico> Avaliar(DadosSistema dados, InfoFirmware firmware, DateTime hoje)
    {
        var itens = new List<ItemDiagnostico>
        {
            AvaliarMemoria(dados),
            AvaliarVersao(dados, hoje),
        };

        if (firmware.Uefi is bool uefi)
        {
            itens.Add(uefi
                ? new ItemDiagnostico("uefi", EstadoDiagnostico.Ok, "Modo UEFI",
                    "O Windows foi instalado em modo UEFI, sem o modo de compatibilidade (CSM).")
                : new ItemDiagnostico("uefi", EstadoDiagnostico.Info, "Windows em modo legado (BIOS/CSM)",
                    "Jogos com anti-cheat como o Vanguard exigem UEFI com Secure Boot no Windows 11. Mudar exige converter o disco (MBR2GPT): procure um guia antes de mexer."));

            if (uefi)
            {
                itens.Add(AvaliarSecureBoot(firmware.SecureBoot));
            }
        }

        itens.Add(AvaliarResizableBar(dados, firmware.Bar1MiB));
        itens.Add(AvaliarVirtualizacao(dados));

        return itens
            .Select((item, i) => (item, i))
            .OrderBy(x => x.item.Estado)
            .ThenBy(x => x.i)
            .Select(x => x.item)
            .ToList();
    }

    // ------------------------------------------------------------------ memória

    private static ItemDiagnostico AvaliarMemoria(DadosSistema d)
    {
        var atual = d.MemoriaVelocidadeAtual;
        if (atual <= 0)
        {
            return new ItemDiagnostico("xmp", EstadoDiagnostico.Info, "Velocidade da memória",
                "Não foi possível ler a velocidade da memória neste PC.");
        }

        var nominal = d.Memorias.Count == 0 ? 0 : d.Memorias.Max(m => m.VelocidadeNominal);
        if (nominal > 0 && nominal - atual >= 200)
        {
            return new ItemDiagnostico("xmp", EstadoDiagnostico.Atencao, "Perfil de memória (XMP / DOCP) desligado",
                $"A memória está rodando a {atual} MHz, mas os seus pentes são de {nominal} MHz. Ligar o perfil costuma dar ganho de FPS, principalmente com processadores Ryzen.",
                PassosXmp);
        }

        if (nominal > 0)
        {
            return new ItemDiagnostico("xmp", EstadoDiagnostico.Ok, "Memória na velocidade certa",
                $"Rodando a {atual} MHz, a velocidade dos seus pentes.");
        }

        var basica = (d.TipoMemoria == "DDR4" && atual <= 2666) || (d.TipoMemoria == "DDR5" && atual <= 4800);
        return basica
            ? new ItemDiagnostico("xmp", EstadoDiagnostico.Verificar, "Confira o perfil de memória (XMP / DOCP)",
                $"A memória está a {atual} MHz, a velocidade básica do {d.TipoMemoria}. Se a etiqueta dos pentes mostrar um número maior (por exemplo, 3200), o perfil está desligado.",
                PassosXmp)
            : new ItemDiagnostico("xmp", EstadoDiagnostico.Ok, "Memória acima da velocidade básica",
                $"Rodando a {atual} MHz: o perfil de memória (XMP / DOCP) parece estar ligado.");
    }

    private static IReadOnlyList<string> PassosXmp(FabricantePlaca f) =>
    [
        PassoReiniciar,
        f switch
        {
            FabricantePlaca.ASUS => "Aperte F7 para o modo avançado e vá em Ai Tweaker › Ai Overclock Tuner. Escolha D.O.C.P., EXPO ou XMP I (o nome muda conforme a placa).",
            FabricantePlaca.MSI => "No modo EZ, clique no botão A-XMP (ou XMP / EXPO) no topo da tela até ele ficar ligado.",
            FabricantePlaca.Gigabyte => "Vá em Tweaker › Extreme Memory Profile (X.M.P.) e escolha Profile1.",
            FabricantePlaca.ASRock => "Vá em OC Tweaker › DRAM Configuration › Load XMP Setting e escolha o Profile 1.",
            _ => "Procure uma opção chamada XMP, DOCP ou EXPO (normalmente nos menus de Overclock, Tweaker ou Memória) e escolha o perfil 1.",
        },
        PassoSalvar,
        "Se o PC não ligar: espere. A maioria das placas volta sozinha para as configurações anteriores depois de algumas tentativas. Se não voltar, limpe a CMOS (veja como no manual da placa).",
    ];

    // ------------------------------------------------------------------ versão da BIOS

    private static ItemDiagnostico AvaliarVersao(DadosSistema d, DateTime hoje)
    {
        if (d.BiosData is not DateTime data)
        {
            return new ItemDiagnostico("versao", EstadoDiagnostico.Info, "Versão da BIOS",
                "Não foi possível ler a data da BIOS.");
        }

        var quando = data.ToString("MM/yyyy", CultureInfo.InvariantCulture);
        if (data < hoje.AddYears(-2))
        {
            return new ItemDiagnostico("versao", EstadoDiagnostico.Verificar, "BIOS antiga",
                $"A sua BIOS ({d.BiosVersao}) é de {quando}. Versões novas costumam trazer correções de estabilidade e melhor compatibilidade com memórias. Atualizar é opcional: só faça com calma e sem risco de faltar luz.",
                PassosAtualizacao);
        }

        return new ItemDiagnostico("versao", EstadoDiagnostico.Ok, "BIOS recente",
            $"Versão {d.BiosVersao}, de {quando}.");
    }

    private static IReadOnlyList<string> PassosAtualizacao(FabricantePlaca f) =>
    [
        "Clique em \"Procurar atualização\" para abrir a busca pela página de suporte da sua placa, e baixe a versão mais recente da BIOS do site oficial do fabricante.",
        "Leia as notas da versão: algumas placas precisam de uma versão intermediária antes da mais nova.",
        "Copie o arquivo para um pendrive formatado em FAT32.",
        f switch
        {
            FabricantePlaca.ASUS => "Na BIOS, abra a ferramenta EZ Flash e escolha o arquivo no pendrive.",
            FabricantePlaca.MSI => "Na BIOS, abra a ferramenta M-Flash e escolha o arquivo no pendrive.",
            FabricantePlaca.Gigabyte => "Na BIOS, abra a ferramenta Q-Flash e escolha o arquivo no pendrive.",
            FabricantePlaca.ASRock => "Na BIOS, abra a ferramenta Instant Flash e escolha o arquivo no pendrive.",
            _ => "Na BIOS, abra a ferramenta de atualização da placa e escolha o arquivo no pendrive.",
        },
        "Não desligue o PC durante a atualização. Depois dela, as configurações voltam ao padrão: ligue o perfil de memória (XMP / DOCP) de novo.",
    ];

    // ------------------------------------------------------------------ Secure Boot

    private static ItemDiagnostico AvaliarSecureBoot(bool? ligado) => ligado switch
    {
        true => new ItemDiagnostico("secureboot", EstadoDiagnostico.Ok, "Secure Boot ligado",
            "Mantenha assim: o Vanguard (Valorant) e outros anti-cheats exigem Secure Boot no Windows 11."),
        false => new ItemDiagnostico("secureboot", EstadoDiagnostico.Atencao, "Secure Boot desligado",
            "O Valorant e outros jogos com anti-cheat exigem Secure Boot no Windows 11.",
            PassosSecureBoot),
        _ => new ItemDiagnostico("secureboot", EstadoDiagnostico.Info, "Secure Boot",
            "Não foi possível ler o estado do Secure Boot."),
    };

    private static IReadOnlyList<string> PassosSecureBoot(FabricantePlaca f) =>
    [
        PassoReiniciar,
        f switch
        {
            FabricantePlaca.ASUS => "Vá em Boot › Secure Boot e mude OS Type para Windows UEFI mode.",
            FabricantePlaca.MSI => "Vá em Settings › Security › Secure Boot e mude para Enabled.",
            FabricantePlaca.Gigabyte => "Vá em Boot, deixe CSM Support em Disabled e depois mude Secure Boot para Enabled.",
            FabricantePlaca.ASRock => "Vá em Security › Secure Boot e mude para Enabled.",
            _ => "Procure a opção Secure Boot (normalmente nos menus Boot ou Security) e mude para Enabled.",
        },
        "Se aparecer um aviso de chaves (keys), escolha a opção de instalar as chaves padrão (Install default keys / Restore Factory Keys).",
        PassoSalvar,
    ];

    // ------------------------------------------------------------------ Resizable BAR

    private static ItemDiagnostico AvaliarResizableBar(DadosSistema d, int? bar1MiB)
    {
        var placa = d.PlacaPrincipal?.Nome ?? "";
        if (placa.Length == 0)
        {
            return new ItemDiagnostico("rebar", EstadoDiagnostico.Info, "Resizable BAR",
                "Não foi possível identificar a placa de vídeo.");
        }

        if (!SuportaResizableBar(placa))
        {
            return new ItemDiagnostico("rebar", EstadoDiagnostico.NaoSeAplica, "Resizable BAR",
                $"A {placa} não tem suporte, então não há nada a fazer aqui.");
        }

        return bar1MiB switch
        {
            > 256 => new ItemDiagnostico("rebar", EstadoDiagnostico.Ok, "Resizable BAR ligado",
                $"A {placa} já está usando o Resizable BAR."),
            not null => new ItemDiagnostico("rebar", EstadoDiagnostico.Atencao, "Resizable BAR desligado",
                $"A {placa} suporta o Resizable BAR, mas ele está desligado. Em alguns jogos ele dá alguns FPS a mais.",
                PassosResizableBar),
            null => new ItemDiagnostico("rebar", EstadoDiagnostico.Verificar, "Confira o Resizable BAR",
                $"A {placa} suporta o Resizable BAR, mas não deu para saber se ele está ligado.",
                PassosResizableBar),
        };
    }

    private static IReadOnlyList<string> PassosResizableBar(FabricantePlaca f) =>
    [
        PassoReiniciar,
        "O Resizable BAR só funciona com o CSM desligado (o Windows precisa estar em modo UEFI).",
        f switch
        {
            FabricantePlaca.ASUS => "Vá em Advanced › PCI Subsystem Settings e ligue Above 4G Decoding e Re-Size BAR Support.",
            FabricantePlaca.MSI => "Vá em Settings › Advanced › PCI Subsystem Settings e ligue Above 4G memory e Re-Size BAR Support.",
            FabricantePlaca.Gigabyte => "Vá em Settings › IO Ports e ligue Above 4G Decoding e Re-Size BAR Support.",
            FabricantePlaca.ASRock => "Vá em Advanced › Chipset Configuration e ligue Above 4G Decoding e C.A.M. (Clever Access Memory) ou Re-Size BAR.",
            _ => "Procure as opções Above 4G Decoding e Re-Size BAR Support (normalmente em Advanced ou PCI) e ligue as duas.",
        },
        PassoSalvar,
    ];

    // ------------------------------------------------------------------ virtualização

    private static ItemDiagnostico AvaliarVirtualizacao(DadosSistema d)
    {
        var ligada = d.HypervisorPresente || d.VirtualizacaoFirmware == true;
        return ligada
            ? new ItemDiagnostico("virt", EstadoDiagnostico.Info, "Virtualização ligada",
                "Não atrapalha jogos. Deixe ligada se você usa WSL, Docker ou máquinas virtuais.")
            : new ItemDiagnostico("virt", EstadoDiagnostico.Info, "Virtualização desligada",
                "Não faz diferença em jogos. Só precisa ligar se você for usar WSL, Docker ou máquinas virtuais.");
    }
}
