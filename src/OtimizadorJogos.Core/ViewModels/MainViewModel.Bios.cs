using System.Collections.ObjectModel;
using System.Globalization;

namespace OtimizadorJogos.Core.ViewModels;

public sealed record PassoNumerado(int Numero, string Texto);

/// <summary>Um item do diagnóstico da BIOS, com o passo a passo para o fabricante escolhido.</summary>
public sealed class DiagnosticoViewModel : ObservableObject
{
    private readonly Func<FabricantePlaca> _fabricante;
    private bool _aberto;

    public DiagnosticoViewModel(ItemDiagnostico item, Func<FabricantePlaca> fabricante)
    {
        Item = item;
        _fabricante = fabricante;
        AlternarCommand = new RelayCommand(() => Aberto = !Aberto);
    }

    public ItemDiagnostico Item { get; }

    public string Titulo => Item.Titulo;

    public string Detalhe => Item.Detalhe;

    public bool TemPassos => Item.TemPassos;

    /// <summary>"Atencao", "Verificar", "Ok", "Info" ou "NaoSeAplica": usado para as cores.</summary>
    public string EstadoTipo => Item.Estado.ToString();

    public string Estado => Item.Estado switch
    {
        EstadoDiagnostico.Atencao => "Atenção",
        EstadoDiagnostico.Verificar => "Verificar",
        EstadoDiagnostico.Ok => "OK",
        EstadoDiagnostico.Info => "Info",
        _ => "N/A",
    };

    public bool Aberto
    {
        get => _aberto;
        set
        {
            if (Set(ref _aberto, value))
            {
                OnPropertyChanged(nameof(RotuloBotao));
            }
        }
    }

    public string RotuloBotao => Aberto ? "Fechar" : "Como fazer";

    public IReadOnlyList<string> Passos => Item.PassosPara(_fabricante());

    public IReadOnlyList<PassoNumerado> PassosNumerados => Passos.Select((p, i) => new PassoNumerado(i + 1, p)).ToList();

    public RelayCommand AlternarCommand { get; }

    internal void AtualizarPassos()
    {
        OnPropertyChanged(nameof(Passos));
        OnPropertyChanged(nameof(PassosNumerados));
    }
}

/// <summary>Botão de fabricante da placa-mãe (muda o passo a passo).</summary>
public sealed class FabricanteViewModel : ObservableObject
{
    private readonly Action<FabricanteViewModel> _aoSelecionar;
    private bool _selecionado;

    public FabricanteViewModel(FabricantePlaca valor, Action<FabricanteViewModel> aoSelecionar)
    {
        Valor = valor;
        _aoSelecionar = aoSelecionar;
    }

    public FabricantePlaca Valor { get; }

    public string Nome => Valor == FabricantePlaca.Outro ? "Outra" : Valor.ToString();

    public bool Selecionado
    {
        get => _selecionado;
        set
        {
            if (value && !_selecionado)
            {
                _aoSelecionar(this);
            }
            else
            {
                OnPropertyChanged();
            }
        }
    }

    internal void MarcarSelecionado(bool valor)
    {
        if (_selecionado != valor)
        {
            _selecionado = valor;
            OnPropertyChanged(nameof(Selecionado));
        }
    }
}

public sealed partial class MainViewModel
{
    private FabricantePlaca _fabricante = FabricantePlaca.Outro;
    private bool _hardwareCarregado;
    private string _erroHardware = "";
    private DadosSistema? _dados;

    public ObservableCollection<DiagnosticoViewModel> Diagnosticos { get; } = [];

    public ObservableCollection<FabricanteViewModel> Fabricantes { get; } = [];

    public bool HardwareCarregado
    {
        get => _hardwareCarregado;
        private set
        {
            if (Set(ref _hardwareCarregado, value))
            {
                OnPropertyChanged(nameof(CarregandoHardware));
            }
        }
    }

    public bool CarregandoHardware => !HardwareCarregado && ErroHardware.Length == 0;

    public string ErroHardware
    {
        get => _erroHardware;
        private set
        {
            if (Set(ref _erroHardware, value))
            {
                OnPropertyChanged(nameof(CarregandoHardware));
                OnPropertyChanged(nameof(TemErroHardware));
            }
        }
    }

    public bool TemErroHardware => ErroHardware.Length > 0;

    public string PlacaMaeTexto => _dados is null ? "Lendo..." : Juntar(_dados.PlacaMaeFabricante, _dados.PlacaMaeModelo, "Não identificada");

    public string BiosVersaoTexto => _dados is null
        ? "Lendo..."
        : Juntar(_dados.BiosVersao, _dados.BiosData?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "", "Não identificada", " · ");

    public string BiosFabricanteTexto => _dados is null ? "Lendo..." : (_dados.BiosFabricante.Length > 0 ? _dados.BiosFabricante : "Não identificado");

    public int BiosParaRevisar => Diagnosticos.Count(d => d.Item.Estado is EstadoDiagnostico.Atencao or EstadoDiagnostico.Verificar);

    public bool TemBiosParaRevisar => BiosParaRevisar > 0;

    public string TextoBiosCartao => BiosParaRevisar == 1 ? "1 item da BIOS para revisar" : $"{BiosParaRevisar} itens da BIOS para revisar";

    public string ResumoBiosCartao => string.Join(" ", Diagnosticos
        .Where(d => d.Item.Estado is EstadoDiagnostico.Atencao or EstadoDiagnostico.Verificar)
        .Take(2)
        .Select(d => d.Titulo + "."));

    public RelayCommand ReiniciarNaBiosCommand { get; private set; } = null!;

    public RelayCommand ProcurarAtualizacaoCommand { get; private set; } = null!;

    public RelayCommand EntenderRiscosCommand { get; private set; } = null!;

    public RelayCommand LerNovamenteCommand { get; private set; } = null!;

    private void InicializarBios()
    {
        foreach (var f in Enum.GetValues<FabricantePlaca>())
        {
            Fabricantes.Add(new FabricanteViewModel(f, SelecionarFabricante));
        }

        Fabricantes.Last().MarcarSelecionado(true);

        ReiniciarNaBiosCommand = Comando(ReiniciarNaBios, () => !Ocupado);
        ProcurarAtualizacaoCommand = Comando(ProcurarAtualizacao, () => _dados is not null);
        EntenderRiscosCommand = Comando(() => MostrarMensagem?.Invoke(
            "Modo avançado: configurações ocultas",
            "Ferramentas como o SCEWIN, da AMI, conseguem mudar opções que a tela da BIOS esconde, direto do Windows. "
            + "Ainda não incluímos isso porque:\n\n"
            + "• só funciona em placas com BIOS AMI;\n"
            + "• o SCEWIN não pode ser distribuído junto com o app (licença da AMI);\n"
            + "• o driver que ele usa está na lista de drivers vulneráveis da Microsoft e pode ser bloqueado pelo Windows ou pelo anti-cheat;\n"
            + "• um valor errado pode impedir o PC de ligar, e aí a reversão não é com um clique: é preciso limpar a CMOS.\n\n"
            + "Por isso, por enquanto, o app mostra o diagnóstico e o passo a passo, e quem muda é você, na tela da BIOS."));
        LerNovamenteCommand = Comando(() => _ = CarregarHardwareAsync(), () => !CarregandoHardware);
    }

    private async Task CarregarHardwareAsync()
    {
        HardwareCarregado = false;
        ErroHardware = "";
        AtualizarComandos();
        try
        {
            var leitura = await Task.Run(() => _leitor.Ler(DateTime.Today));
            _dados = leitura.Dados;
            PreencherHardware(leitura.Dados);

            var detectado = DiagnosticoBios.DetectarFabricante(leitura.Dados.PlacaMaeFabricante);
            SelecionarFabricante(Fabricantes.First(f => f.Valor == detectado));

            Diagnosticos.Clear();
            foreach (var item in leitura.Diagnostico)
            {
                Diagnosticos.Add(new DiagnosticoViewModel(item, () => _fabricante));
            }

            // O primeiro item que pede ação já vem aberto
            var primeiro = Diagnosticos.FirstOrDefault(d => d.TemPassos && d.Item.Estado == EstadoDiagnostico.Atencao);
            if (primeiro is not null)
            {
                primeiro.Aberto = true;
            }

            var xmp = leitura.Diagnostico.FirstOrDefault(i => i.Id == "xmp");
            Memoria.Alerta = xmp?.Estado is EstadoDiagnostico.Atencao or EstadoDiagnostico.Verificar;

            HardwareCarregado = true;
        }
        catch (Exception ex)
        {
            ErroHardware = "Não foi possível ler o hardware: " + ex.Message;
            foreach (var cartao in new[] { Processador, PlacaVideo, Memoria, Monitor })
            {
                if (cartao.Nome == "Lendo...")
                {
                    cartao.Nome = "Não identificado";
                }
            }
        }
        finally
        {
            OnPropertyChanged(nameof(PlacaMaeTexto));
            OnPropertyChanged(nameof(BiosVersaoTexto));
            OnPropertyChanged(nameof(BiosFabricanteTexto));
            OnPropertyChanged(nameof(BiosParaRevisar));
            OnPropertyChanged(nameof(TemBiosParaRevisar));
            OnPropertyChanged(nameof(TextoBiosCartao));
            OnPropertyChanged(nameof(ResumoBiosCartao));
            OnPropertyChanged(nameof(Subtitulo));
            AtualizarComandos();
        }
    }

    private void SelecionarFabricante(FabricanteViewModel escolhido)
    {
        _fabricante = escolhido.Valor;
        foreach (var f in Fabricantes)
        {
            f.MarcarSelecionado(f == escolhido);
        }

        foreach (var d in Diagnosticos)
        {
            d.AtualizarPassos();
        }
    }

    private void ReiniciarNaBios()
    {
        var aviso = Pendentes > 0
            ? "Você tem alterações que ainda não foram aplicadas e elas serão perdidas.\n\n"
            : "";
        var confirmado = Confirmar?.Invoke(
            "Reiniciar na BIOS",
            aviso + "O PC vai reiniciar agora e abrir a tela da BIOS. Salve o que estiver aberto antes.\n\nReiniciar agora?") ?? false;
        if (!confirmado)
        {
            return;
        }

        try
        {
            _armazenamento.Log("Reiniciando direto na BIOS.");
            _sistema.ReiniciarNaBios();
        }
        catch (Exception ex)
        {
            MostrarMensagem?.Invoke("Não foi possível reiniciar na BIOS", ex.Message);
        }
    }

    private void ProcurarAtualizacao()
    {
        if (_dados is null)
        {
            return;
        }

        var busca = Uri.EscapeDataString($"{_dados.PlacaMaeFabricante} {_dados.PlacaMaeModelo} BIOS download suporte".Trim());
        try
        {
            _sistema.AbrirUrl($"https://www.google.com/search?q={busca}");
        }
        catch (Exception ex)
        {
            MostrarMensagem?.Invoke("Não foi possível abrir o navegador", ex.Message);
        }
    }

    private static string Juntar(string a, string b, string vazio, string separador = " ")
    {
        var partes = new[] { a, b }.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        return partes.Count == 0 ? vazio : string.Join(separador, partes);
    }
}
