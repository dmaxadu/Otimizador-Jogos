using System.Globalization;
using System.Text.RegularExpressions;

namespace OtimizadorJogos.Core;

/// <summary>Resultado da leitura do PC: hardware, firmware e diagnóstico da BIOS.</summary>
public sealed record LeituraSistema(DadosSistema Dados, InfoFirmware Firmware, IReadOnlyList<ItemDiagnostico> Diagnostico);

/// <summary>Lê o hardware e o firmware. Nunca altera nada.</summary>
public sealed class LeitorSistema
{
    private const string ChaveSecureBoot = @"HKLM:\SYSTEM\CurrentControlSet\Control\SecureBoot\State";

    private readonly IRegistro _registro;
    private readonly ISistema _sistema;

    public LeitorSistema(IRegistro registro, ISistema sistema)
    {
        _registro = registro;
        _sistema = sistema;
    }

    public LeituraSistema Ler(DateTime hoje)
    {
        var dados = LerDados();
        var firmware = LerFirmware(dados);
        return new LeituraSistema(dados, firmware, DiagnosticoBios.Avaliar(dados, firmware, hoje));
    }

    public DadosSistema LerDados()
    {
        var (_, saida) = _sistema.Executar("powershell.exe", DadosSistema.ArgumentosColeta(), TimeSpan.FromSeconds(60));
        var inicio = saida.IndexOf('{');
        var fim = saida.LastIndexOf('}');
        if (inicio < 0 || fim <= inicio)
        {
            throw new InvalidOperationException("Não foi possível ler as informações do hardware.");
        }

        return DadosSistema.DeJson(saida[inicio..(fim + 1)]);
    }

    public InfoFirmware LerFirmware(DadosSistema dados)
    {
        bool? uefi = _sistema.ObterTipoFirmware() switch
        {
            2 => true,
            1 => false,
            _ => null,
        };

        bool? secureBoot = null;
        if (_registro.TentarLer(ChaveSecureBoot, "UEFISecureBootEnabled", out _, out var valor) && valor is not null)
        {
            secureBoot = Convert.ToInt32(valor, CultureInfo.InvariantCulture) == 1;
        }

        int? bar1 = null;
        var placa = dados.PlacaPrincipal?.Nome ?? "";
        if (Regex.IsMatch(placa, "NVIDIA|GeForce|RTX", RegexOptions.IgnoreCase) && DiagnosticoBios.SuportaResizableBar(placa))
        {
            try
            {
                var (codigo, saida) = _sistema.Executar("nvidia-smi.exe", "-q -d MEMORY", TimeSpan.FromSeconds(15));
                bar1 = codigo == 0 ? DiagnosticoBios.LerBar1(saida) : null;
            }
            catch (Exception)
            {
                // nvidia-smi ausente: o diagnóstico mostra "Confira" em vez de adivinhar
            }
        }

        return new InfoFirmware(uefi, secureBoot, bar1);
    }
}
