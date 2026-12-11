using ThixPdf.Core.Business;
using ThixPdf.Dialogs;
using ThixPdf.Pdf;

namespace ThixPdf.Editor;

/// <summary>A form field of a page by the index of its widget (<see cref="PdfFormField.AnnotationIndex"/>).</summary>
public readonly record struct FieldRef(int Page, int AnnotationIndex);

/// <summary>
/// Designing a form like in Word: while the tab Formular is open (or "Felder bearbeiten" is on) the fields are objects – a click selects one, a drag
/// moves it, the handles resize it, a double click opens its properties, Entf deletes it, Strg while dragging copies it. A field tool puts a field in
/// with one click (a free name, no dialog); a radio button joins the selected group.
/// </summary>
public sealed partial class PdfEditor
{
    private bool _isDesigningForm;

    /// <summary>The selected form field (only while designing the form).</summary>
    public FieldRef? SelectedField { get; private set; }

    /// <summary>The fields are objects to arrange, not to fill (tab Formular, "Felder bearbeiten").</summary>
    public bool IsDesigningForm
    {
        get => _isDesigningForm;
        set
        {
            if (_isDesigningForm == value)
            {
                return;
            }

            CommitOpenEditors();
            _isDesigningForm = value;
            if (!value)
            {
                SelectedField = null;
            }

            SelectionChanged();
        }
    }

    /// <summary>The field of a reference (null when it is gone).</summary>
    public PdfFormField? Field(FieldRef reference) =>
        reference.Page < Document.PageCount ? FormFields(reference.Page).FirstOrDefault(field => field.AnnotationIndex == reference.AnnotationIndex) : null;

    public void SelectField(FieldRef? reference)
    {
        SelectedField = reference;
        if (reference is not null)
        {
            SelectedAnnotation = null;
            SelectedElement = null;
            TextSelection = null;
        }

        SelectionChanged();
    }

    /// <summary>The topmost field under a point while designing (read-only and buttons included).</summary>
    private FieldRef? HitDesignField(int page, PdfPoint point)
    {
        var tolerance = HitTolerance / Math.Max(0.2, Panel.Scale);
        var field = FormFields(page).LastOrDefault(candidate => candidate.Rect.Inflate(tolerance, tolerance).Contains(point));
        return field is null ? null : new FieldRef(page, field.AnnotationIndex);
    }

    /// <summary>A field tool: the field goes in at once (a click: its usual size there; a drag: that rectangle) and is selected.</summary>
    private void InsertField(int page, PdfRect rect, EditorTool tool)
    {
        var kind = FieldKindOf(tool);
        var names = FieldNames();
        var group = SelectedField is { } selected && Field(selected) is { Kind: PdfFormFieldKind.RadioButton } radio && kind == PdfNewFieldKind.RadioButton ? radio.Name : null;
        var field = PageDesignService.QuickField(kind, page, rect, [.. names, .. RadioButtonNames(group)], group);
        if (!Transform(PdfDialogs.FieldTitle(kind), bytes => PdfDocumentTools.AddFormField(bytes, field)))
        {
            return;
        }

        Tool = EditorTool.Select;
        _isDesigningForm = true;
        var created = FormFields(page).Where(candidate => candidate.Name == field.Name).OrderBy(candidate => Distance(candidate.Rect.Center, rect.Center)).FirstOrDefault();
        SelectField(created is null ? null : new FieldRef(page, created.AnnotationIndex));
    }

    /// <summary>The buttons of a radio group, once per button (the next export value counts them).</summary>
    private IEnumerable<string> RadioButtonNames(string? group) => group is null
        ? []
        : Enumerable.Range(0, Document.PageCount).SelectMany(FormFields).Where(field => field.Name == group).Select(field => field.Name).Skip(1);

    private void MoveField(FieldRef reference, PdfRect rect, string description)
    {
        rect = ClampToPage(reference.Page, rect);
        if (Transform(description, bytes => PdfDocumentTools.SetFormFieldRect(bytes, reference.Page, reference.AnnotationIndex, rect)))
        {
            SelectField(reference);
        }
    }

    /// <summary>A copy of a field at <paramref name="rect"/> under a free name (a radio button: another button of its group); the copy is selected.</summary>
    private void DuplicateField(FieldRef reference, PdfRect rect)
    {
        if (Field(reference) is not { } field)
        {
            return;
        }

        rect = ClampToPage(reference.Page, rect);
        var names = FieldNames();
        var name = field.Kind == PdfFormFieldKind.RadioButton ? field.Name : PdfToolService.SuggestFieldName(NewKindOf(field), names);
        if (!Transform("Feld duplizieren", bytes => PdfDocumentTools.DuplicateFormField(bytes, reference.Page, reference.AnnotationIndex, name, reference.Page, rect)))
        {
            return;
        }

        var copy = FormFields(reference.Page).Where(candidate => candidate.Name == name).OrderBy(candidate => Distance(candidate.Rect.Center, rect.Center)).FirstOrDefault();
        SelectField(copy is null ? null : new FieldRef(reference.Page, copy.AnnotationIndex));
    }

    /// <summary>Feld › Eigenschaften (a double click): name, tool tip, required, read-only, font size, choices … – changed in place.</summary>
    public async Task EditFieldPropertiesAsync()
    {
        if (SelectedField is not { } reference || Field(reference) is not { } field)
        {
            return;
        }

        var names = FieldNames();
        await PdfDialogs.FieldPropertiesAsync(_window, field, form =>
        {
            var properties = PageDesignService.ToFieldProperties(field, form, names);
            return Transform("Feldeigenschaften", bytes => PdfDocumentTools.UpdateFormField(bytes, field.Name, properties));
        });
        SelectField(Field(reference) is null ? null : reference);
    }

    /// <summary>Entf while designing: the field goes (Rückgängig brings it back).</summary>
    private void DeleteSelectedField()
    {
        if (SelectedField is not { } selected || Field(selected) is not { } field)
        {
            return;
        }

        if (Transform("Feld löschen", bytes => PdfDocumentTools.RemoveFormField(bytes, field.Name)))
        {
            SelectField(null);
        }
    }

    private static PdfNewFieldKind NewKindOf(PdfFormField field) => field.Kind switch
    {
        PdfFormFieldKind.CheckBox => PdfNewFieldKind.CheckBox,
        PdfFormFieldKind.RadioButton => PdfNewFieldKind.RadioButton,
        PdfFormFieldKind.ComboBox => PdfNewFieldKind.ComboBox,
        PdfFormFieldKind.ListBox => PdfNewFieldKind.ListBox,
        PdfFormFieldKind.Signature => PdfNewFieldKind.Signature,
        PdfFormFieldKind.PushButton => PdfNewFieldKind.PushButton,
        _ => field.IsMultiline ? PdfNewFieldKind.MultilineText : PdfNewFieldKind.Text,
    };
}
