using System.Collections.ObjectModel;
using System.Globalization;

namespace OtimizadorJogos.Core.ViewModels;

public sealed record ItemHistorico(string Texto, string Caminho);

public sealed partial class MainViewModel
{
    private string _textoBackup = "";
    private bool _backupAtivo;

    /// <summary>Ajustes que estão no backup ativo (podem ser revertidos).</summary>
    public ObservableCollection<string> ItensNoBackup { get; } = [];

    public ObservableCollection<ItemHistorico> Historico { get; } = [];

    public bool BackupAtivo
    {
        get => _backupAtivo;
        private set => Set(ref _backupAtivo, value);
    }

    public string TextoBackup
    {
        get => _textoBackup;
        private set => Set(ref _textoBackup, value);
    }

    public string PastaBackup => _armazenamento.Pasta;

    public bool TemHistorico => Historico.Count > 0;

    public RelayCommand AbrirRepositorioCommand { get; private set; } = null!;

    private void InicializarBackup()
    {
        AbrirRepositorioCommand = Comando(() =>
        {
            try
            {
                _sistema.AbrirUrl(EnderecoRepositorio);
            }
            catch (Exception ex)
            {
                MostrarMensagem?.Invoke("Não foi possível abrir o navegador", ex.Message);
            }
        });
    }

    private void AtualizarBackup()
    {
        Backup? backup = null;
        TextoBackup = "";
        try
        {
            backup = _armazenamento.Carregar();
        }
        catch (Exception ex)
        {
            TextoBackup = "Não foi possível ler o backup: " + ex.Message;
        }

        ItensNoBackup.Clear();
        if (backup is null)
        {
            BackupAtivo = false;
            if (!TextoBackup.StartsWith("Não foi possível", StringComparison.Ordinal))
            {
                TextoBackup = "Nenhum ajuste aplicado. O Windows está com as configurações originais.";
            }
        }
        else
        {
            BackupAtivo = true;
            foreach (var item in backup.Itens)
            {
                ItensNoBackup.Add(Ajustes.FirstOrDefault(a => a.Definicao.Id == item.Id)?.Titulo ?? item.Id);
            }

            var desde = DateTime.TryParseExact(backup.Data, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? d.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture)
                : backup.Data;
            TextoBackup = backup.Itens.Count == 1
                ? $"1 ajuste aplicado desde {desde}. O valor original está guardado."
                : $"{backup.Itens.Count} ajustes aplicados desde {desde}. Os valores originais estão guardados.";
        }

        Historico.Clear();
        foreach (var arquivo in _armazenamento.ListarHistorico().Take(10))
        {
            var nome = Path.GetFileNameWithoutExtension(arquivo).Replace("backup-revertido-", "", StringComparison.Ordinal);
            var texto = DateTime.TryParseExact(nome, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var quando)
                ? "Tudo revertido em " + quando.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture)
                : Path.GetFileName(arquivo);
            Historico.Add(new ItemHistorico(texto, arquivo));
        }

        OnPropertyChanged(nameof(TemHistorico));
    }
}
