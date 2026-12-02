using System.Collections.ObjectModel;
using System.Linq;
using Alejandria.Models;
using Alejandria.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Alejandria.Views;

// Alta o edición de modelo
public sealed partial class AddModelDialog : ContentDialog
{
    private readonly int _editingId;
    private readonly IReadOnlyList<ModelRecord> _existingRecords;

    // Áreas donde se va a registrar, según los números de parte capturados
    public ObservableCollection<string> AreasPreview { get; } = new();

    // Lo capturado, después de Guardar
    public ModelRecord? Result { get; private set; }

    public AddModelDialog() : this(null, Array.Empty<ModelRecord>())
    {
    }

    public AddModelDialog(IReadOnlyList<ModelRecord> existingRecords) : this(null, existingRecords)
    {
    }

    public AddModelDialog(ModelRecord? existing, IReadOnlyList<ModelRecord> existingRecords)
    {
        InitializeComponent();
        _existingRecords = existingRecords;

        // Misma lista que Configurar
        QuienRecibeBox.ItemsSource = ConfigStatusHelper.Responsables;

        if (existing is not null)
        {
            _editingId = existing.Id;
            TituloText.Text = "Editar modelo";
            GuardarButton.Content = "Guardar cambios";

            NombreModeloBox.Text = existing.NombreModelo;
            NumeroParteSmtBox.Text = existing.NumeroParteSmt;
            NumeroParteBeBox.Text = existing.NumeroParteBe;
            NumeroParteTlaBox.Text = existing.NumeroParteTla;
            QuienRecibeBox.SelectedItem = ConfigStatusHelper.Responsables.FirstOrDefault(r => r == ConfigStatusHelper.NormalizarResponsable(existing.QuienRecibeDocumento));
            FechaSolicitudPicker.Date = new DateTimeOffset(existing.FechaSolicitud);
            QuienMandaBox.Text = existing.QuienMandoDocumento;

            // Si ya coinciden, se marca el checkbox
            if (!string.IsNullOrWhiteSpace(existing.NumeroParteSmt) && existing.NumeroParteSmt == existing.NumeroParteBe)
            {
                BeMismoQueSmtCheck.IsOn = true;
            }
            if (!string.IsNullOrWhiteSpace(existing.NumeroParteSmt) && existing.NumeroParteSmt == existing.NumeroParteTla)
            {
                TlaMismoQueSmtCheck.IsOn = true;
            }
        }
        else
        {
            FechaSolicitudPicker.Date = DateTimeOffset.Now;
        }

        NumeroParteSmtBox.LostFocus += NumeroParte_LostFocus;
        NumeroParteBeBox.LostFocus += NumeroParte_LostFocus;
        NumeroParteTlaBox.LostFocus += NumeroParte_LostFocus;

        // Al editar ya viene lleno, se valida sin marcar errores
        _listo = true;
        Validar(mostrarErrores: false);
    }

    // Si el número ya existe en otro registro y no hay nombre, lo llena
    private void NumeroParte_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(NombreModeloBox.Text) || sender is not TextBox box || string.IsNullOrWhiteSpace(box.Text))
        {
            return;
        }

        var numero = box.Text.Trim();
        var coincidencia = _existingRecords.FirstOrDefault(r =>
            r.Id != _editingId &&
            (string.Equals(r.NumeroParteSmt, numero, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(r.NumeroParteBe, numero, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(r.NumeroParteTla, numero, StringComparison.OrdinalIgnoreCase)));

        if (coincidencia is not null)
        {
            NombreModeloBox.Text = coincidencia.NombreModelo;
        }
    }

    // BE igual que SMT

    private void BeMismoQueSmt_Toggled(object sender, RoutedEventArgs e)
    {
        if (BeMismoQueSmtCheck.IsOn)
        {
            BeMismoQueSmtCheck_Checked(sender, e);
        }
        else
        {
            BeMismoQueSmtCheck_Unchecked(sender, e);
        }
    }

    private void BeMismoQueSmtCheck_Checked(object sender, RoutedEventArgs e)
    {
        NumeroParteBeBox.Text = NumeroParteSmtBox.Text;
        NumeroParteBeBox.IsEnabled = false;
        NumeroParteSmtBox.TextChanged += SincronizarBeConSmt;
    }

    private void BeMismoQueSmtCheck_Unchecked(object sender, RoutedEventArgs e)
    {
        NumeroParteBeBox.IsEnabled = true;
        NumeroParteSmtBox.TextChanged -= SincronizarBeConSmt;
    }

    private void SincronizarBeConSmt(object sender, TextChangedEventArgs e) => NumeroParteBeBox.Text = NumeroParteSmtBox.Text;

    // TLA igual que SMT

    private void TlaMismoQueSmt_Toggled(object sender, RoutedEventArgs e)
    {
        if (TlaMismoQueSmtCheck.IsOn)
        {
            TlaMismoQueSmtCheck_Checked(sender, e);
        }
        else
        {
            TlaMismoQueSmtCheck_Unchecked(sender, e);
        }
    }

    private void TlaMismoQueSmtCheck_Checked(object sender, RoutedEventArgs e)
    {
        NumeroParteTlaBox.Text = NumeroParteSmtBox.Text;
        NumeroParteTlaBox.IsEnabled = false;
        NumeroParteSmtBox.TextChanged += SincronizarTlaConSmt;
    }

    private void TlaMismoQueSmtCheck_Unchecked(object sender, RoutedEventArgs e)
    {
        NumeroParteTlaBox.IsEnabled = true;
        NumeroParteSmtBox.TextChanged -= SincronizarTlaConSmt;
    }

    private void SincronizarTlaConSmt(object sender, TextChangedEventArgs e) => NumeroParteTlaBox.Text = NumeroParteSmtBox.Text;

    private int? _duplicadoAvisadoParaId;

    private void CerrarButton_Click(object sender, RoutedEventArgs e) => Hide();

    // Guardar: valida, avisa si el número ya existe y cierra con el resultado
    private void GuardarButton_Click(object sender, RoutedEventArgs e)
    {
        var nombre = NombreModeloBox.Text?.Trim() ?? string.Empty;
        var parteSmt = NumeroParteSmtBox.Text?.Trim() ?? string.Empty;
        var parteBe = NumeroParteBeBox.Text?.Trim() ?? string.Empty;
        var parteTla = NumeroParteTlaBox.Text?.Trim() ?? string.Empty;
        var quienRecibe = QuienRecibeBox.SelectedItem as string ?? string.Empty;

        // Número de modelo = número de parte con prioridad SMT > BE > TLA
        var numero = !string.IsNullOrWhiteSpace(parteSmt) ? parteSmt
            : !string.IsNullOrWhiteSpace(parteBe) ? parteBe
            : parteTla;

        if (!Validar(mostrarErrores: true))
        {
            return;
        }

        // No se pueden abrir dos ContentDialog, se avisa en un InfoBar y se confirma con otro clic
        var duplicado = EncontrarNumeroParteDuplicado(parteSmt, parteBe, parteTla);
        if (duplicado is not null && duplicado.Id != _duplicadoAvisadoParaId)
        {
            DuplicadoInfoBar.Message = $"\"{duplicado.NumeroModelo} — {duplicado.NombreModelo}\" ya tiene capturado uno de estos números de parte. Dale clic a \"Guardar\" otra vez para guardarlo de todos modos.";
            DuplicadoInfoBar.IsOpen = true;
            _duplicadoAvisadoParaId = duplicado.Id;
            return;
        }

        Result = new ModelRecord
        {
            Id = _editingId,
            NumeroModelo = numero,
            NombreModelo = nombre,
            NumeroParteSmt = parteSmt,
            NumeroParteBe = parteBe,
            NumeroParteTla = parteTla,
            QuienRecibeDocumento = quienRecibe,
            FechaSolicitud = (FechaSolicitudPicker.Date ?? DateTimeOffset.Now).Date,
            QuienMandoDocumento = QuienMandaBox.Text?.Trim() ?? string.Empty
        };

        Hide();
    }

    // Si algún número de parte ya es de otro registro
    private ModelRecord? EncontrarNumeroParteDuplicado(string parteSmt, string parteBe, string parteTla)
    {
        bool Coincide(ModelRecord r, string numero) =>
            !string.IsNullOrWhiteSpace(numero) &&
            (string.Equals(r.NumeroParteSmt, numero, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(r.NumeroParteBe, numero, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(r.NumeroParteTla, numero, StringComparison.OrdinalIgnoreCase));

        return _existingRecords.FirstOrDefault(r =>
            r.Id != _editingId && (Coincide(r, parteSmt) || Coincide(r, parteBe) || Coincide(r, parteTla)));
    }

    // Validación en vivo

    private bool _listo;
    private readonly HashSet<string> _tocados = new();

    private void CampoTexto_Changed(object sender, TextChangedEventArgs e)
    {
        if (sender is FrameworkElement campo)
        {
            _tocados.Add(campo.Name);
        }

        Validar(mostrarErrores: false);
    }

    private void QuienRecibe_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _tocados.Add(QuienRecibeBox.Name);
        Validar(mostrarErrores: false);
    }

    // Habilita Guardar y marca errores en lo ya tocado
    private bool Validar(bool mostrarErrores)
    {
        if (!_listo)
        {
            return false;
        }

        var faltaNombre = string.IsNullOrWhiteSpace(NombreModeloBox.Text);
        var faltaNumero = string.IsNullOrWhiteSpace(NumeroParteSmtBox.Text)
            && string.IsNullOrWhiteSpace(NumeroParteBeBox.Text)
            && string.IsNullOrWhiteSpace(NumeroParteTlaBox.Text);
        var faltaQuien = QuienRecibeBox.SelectedItem is not string;

        var tocoNumero = _tocados.Contains(NumeroParteSmtBox.Name)
            || _tocados.Contains(NumeroParteBeBox.Name)
            || _tocados.Contains(NumeroParteTlaBox.Name);

        MostrarError(NombreErrorText, faltaNombre && (mostrarErrores || _tocados.Contains(NombreModeloBox.Name)), "Escribe el nombre del modelo.");
        MostrarError(NumeroParteErrorText, faltaNumero && (mostrarErrores || tocoNumero), "Captura al menos un número de parte (SMT, BE o TLA).");
        MostrarError(QuienRecibeErrorText, faltaQuien && (mostrarErrores || _tocados.Contains(QuienRecibeBox.Name)), "Elige quién recibe el documento.");

        // Vista previa de las áreas, SMT y BE juntos son SMT-BE
        var preview = new ModelRecord
        {
            NumeroParteSmt = NumeroParteSmtBox.Text?.Trim() ?? string.Empty,
            NumeroParteBe = NumeroParteBeBox.Text?.Trim() ?? string.Empty,
            NumeroParteTla = NumeroParteTlaBox.Text?.Trim() ?? string.Empty
        };
        AreasPreview.Clear();
        foreach (var area in preview.AreasDisponibles)
        {
            AreasPreview.Add(area);
        }
        AreasPreviewVacioText.Visibility = AreasPreview.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var valido = !faltaNombre && !faltaNumero && !faltaQuien;

        // Aviso de qué falta
        var faltantes = new List<string>();
        if (faltaNombre) faltantes.Add("nombre");
        if (faltaNumero) faltantes.Add("número de parte");
        if (faltaQuien) faltantes.Add("quién recibe");
        FaltantesText.Text = $"Faltan: {string.Join(", ", faltantes)}";
        FaltantesText.Visibility = valido ? Visibility.Collapsed : Visibility.Visible;
        ListoText.Visibility = valido ? Visibility.Visible : Visibility.Collapsed;

        GuardarButton.IsEnabled = valido;
        return valido;
    }

    private static void MostrarError(TextBlock texto, bool mostrar, string mensaje)
    {
        texto.Text = mensaje;
        texto.Visibility = mostrar ? Visibility.Visible : Visibility.Collapsed;
    }
}
