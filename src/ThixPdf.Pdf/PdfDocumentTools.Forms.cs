using System.Text;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using ThixPdf.Pdf.Internal;

namespace ThixPdf.Pdf;

/// <summary>
/// Operations PDFium cannot do, implemented with PDFsharp 6.2.4 on bytes. Each call returns new bytes; the input is
/// first normalised by a PDFium full save (which also removes encryption, so results are never encrypted - use
/// <see cref="Encrypt"/> afterwards if needed). Re-open the result with <see cref="PdfFile.Open"/>.
/// </summary>
public static partial class PdfDocumentTools
{
    private const int FlagReadOnly = 1 << 0;
    private const int FlagRequired = 1 << 1;
    private const int FlagMultiline = 1 << 12;
    private const int FlagNoToggleToOff = 1 << 14;
    private const int FlagRadio = 1 << 15;
    private const int FlagPushButton = 1 << 16;
    private const int FlagCombo = 1 << 17;
    private const int FlagEdit = 1 << 18;
    private const int FlagMultiSelect = 1 << 21;

    private const int AnnotationFlagPrint = 4;

    /// <summary>
    /// Adds a form field with its widget and complete appearance streams (check boxes and radio buttons get on/off
    /// states). Throws a <see cref="PdfException"/> (German message) if the name is taken.
    /// </summary>
    public static byte[] AddFormField(byte[] pdf, PdfNewField field, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(field);
        ValidateFieldName(field.Name);
        var rect = field.Rect.Normalize();
        if (rect.IsEmpty)
        {
            throw new ArgumentException("The field rectangle must not be empty.", nameof(field));
        }

        var (normalized, geometry, _) = PdfSharpBridge.Normalize(pdf, password, field.PageIndex);
        using var document = PdfSharpBridge.OpenForModify(normalized);
        var acroForm = GetOrCreateAcroForm(document);
        var fields = GetOrCreateArray(acroForm, "/Fields", document);
        var page = document.Pages[field.PageIndex];
        var existing = FindField(fields, field.Name);
        var context = new FieldContext(document, page, acroForm, geometry, rect, field);

        if (field.Kind == PdfNewFieldKind.RadioButton)
        {
            AddRadioButton(context, fields, existing);
        }
        else
        {
            if (existing is not null)
            {
                throw new PdfException(F("Ein Formularfeld mit dem Namen „{0}“ ist bereits vorhanden.", "A form field named “{0}” already exists.", field.Name));
            }

            var widget = CreateFieldWidget(context);
            fields.Elements.Add(widget.Reference!);
            AddToAnnots(page, widget);
        }

        return PdfSharpBridge.Save(document);
    }

    /// <summary>Removes a form field (by its fully qualified name) and all its widgets.</summary>
    public static byte[] RemoveFormField(byte[] pdf, string fieldName, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentException.ThrowIfNullOrEmpty(fieldName);
        var normalized = PdfSharpBridge.Normalize(pdf, password);
        using var document = PdfSharpBridge.OpenForModify(normalized);
        var acroForm = document.Internals.Catalog.Elements.GetDictionary("/AcroForm");
        var fields = acroForm?.Elements.GetArray("/Fields");
        var found = fields is null ? null : FindField(fields, fieldName);
        if (found is null)
        {
            throw new PdfException(F("Das Formularfeld „{0}“ wurde nicht gefunden.", "The form field “{0}” was not found.", fieldName));
        }

        var (field, container) = found.Value;
        var widgets = new HashSet<PdfDictionary>();
        CollectWidgets(field, widgets, 0);
        foreach (var page in document.Pages)
        {
            var annots = page.Elements.GetArray("/Annots");
            if (annots is null)
            {
                continue;
            }

            for (var i = annots.Elements.Count - 1; i >= 0; i--)
            {
                if (annots.Elements.GetDictionary(i) is { } annotation && widgets.Contains(annotation))
                {
                    annots.Elements.RemoveAt(i);
                }
            }
        }

        RemoveFromArray(container, field);
        return PdfSharpBridge.Save(document);
    }

    // Creation ----------------------------------------------------------------------------

    private sealed record FieldContext(PdfDocument Document, PdfPage Page, PdfDictionary AcroForm, PageGeometry Geometry, PdfRect Rect, PdfNewField Field)
    {
        /// <summary>Size of the field as the reader sees it (appearance box).</summary>
        public double Width => Rect.Width;

        public double Height => Rect.Height;
    }

    private static PdfDictionary CreateFieldWidget(FieldContext context)
    {
        var field = context.Field;
        var document = context.Document;
        var widget = NewWidget(context);
        widget.Elements["/T"] = PdfSharpBridge.Text(field.Name);
        if (!string.IsNullOrEmpty(field.Tooltip))
        {
            widget.Elements["/TU"] = PdfSharpBridge.Text(field.Tooltip);
        }

        var flags = (field.IsReadOnly ? FlagReadOnly : 0) | (field.IsRequired ? FlagRequired : 0);
        var multiline = field.Kind == PdfNewFieldKind.MultilineText;
        var defaultAppearance = $"/Helv {FieldAppearances.F(Math.Max(0, field.FontSize))} Tf 0 g";
        var value = field.DefaultValue ?? string.Empty;
        string? normal = null;

        switch (field.Kind)
        {
            case PdfNewFieldKind.Text:
            case PdfNewFieldKind.MultilineText:
                widget.Elements["/FT"] = new PdfName("/Tx");
                flags |= multiline ? FlagMultiline : 0;
                widget.Elements["/DA"] = new PdfString(defaultAppearance);
                if (field.MaxLength > 0)
                {
                    widget.Elements["/MaxLen"] = new PdfInteger(field.MaxLength);
                    value = value.Length > field.MaxLength ? value[..field.MaxLength] : value;
                }

                if (value.Length > 0)
                {
                    widget.Elements["/V"] = PdfSharpBridge.Text(value);
                    widget.Elements["/DV"] = PdfSharpBridge.Text(value);
                }

                normal = NormalAppearance(new FieldLook(field.Kind, value, field.FontSize), context.Width, context.Height);
                break;

            case PdfNewFieldKind.ComboBox:
            case PdfNewFieldKind.ListBox:
                var isCombo = field.Kind == PdfNewFieldKind.ComboBox;
                widget.Elements["/FT"] = new PdfName("/Ch");
                flags |= isCombo ? FlagCombo | (field.IsEditable ? FlagEdit : 0) : (field.IsMultiSelect ? FlagMultiSelect : 0);
                widget.Elements["/DA"] = new PdfString(defaultAppearance);
                var options = new PdfArray(document);
                foreach (var option in field.Options)
                {
                    options.Elements.Add(PdfSharpBridge.Text(option));
                }

                widget.Elements["/Opt"] = options;
                var selected = field.Options.ToList().IndexOf(value);
                if (selected >= 0 || (isCombo && field.IsEditable && value.Length > 0))
                {
                    widget.Elements["/V"] = PdfSharpBridge.Text(value);
                    widget.Elements["/DV"] = PdfSharpBridge.Text(value);
                }

                if (selected >= 0 && !isCombo)
                {
                    widget.Elements["/I"] = new PdfArray(document, new PdfInteger(selected));
                }

                normal = NormalAppearance(new FieldLook(field.Kind, value, field.FontSize, field.Options, selected, field.IsEditable), context.Width, context.Height);
                break;

            case PdfNewFieldKind.CheckBox:
                widget.Elements["/FT"] = new PdfName("/Btn");
                widget.Elements["/DA"] = new PdfString("/ZaDb 0 Tf 0 g");
                var onState = StateName(field.ExportValue, "Ja");
                widget.Elements["/V"] = new PdfName(field.IsChecked ? onState : "/Off");
                widget.Elements["/AS"] = new PdfName(field.IsChecked ? onState : "/Off");
                SetCharacteristics(context, widget, "4");
                SetOnOffAppearance(context, widget, onState, FieldAppearances.CheckBox(context.Width, context.Height, true), FieldAppearances.CheckBox(context.Width, context.Height, false));
                break;

            case PdfNewFieldKind.Signature:
                widget.Elements["/FT"] = new PdfName("/Sig");
                normal = NormalAppearance(new FieldLook(field.Kind, string.Empty, 0), context.Width, context.Height);
                break;

            case PdfNewFieldKind.PushButton:
                widget.Elements["/FT"] = new PdfName("/Btn");
                flags |= FlagPushButton;
                widget.Elements["/DA"] = new PdfString(defaultAppearance);
                SetCharacteristics(context, widget, value);
                normal = NormalAppearance(new FieldLook(field.Kind, value, field.FontSize), context.Width, context.Height);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(context), field.Kind, "Unsupported field kind.");
        }

        widget.Elements["/Ff"] = new PdfInteger(flags);
        if (normal is not null)
        {
            if (!widget.Elements.ContainsKey("/MK"))
            {
                SetCharacteristics(context, widget, null);
            }

            var appearance = new PdfDictionary(document);
            appearance.Elements["/N"] = CreateAppearanceStream(context, normal).Reference;
            widget.Elements["/AP"] = appearance;
        }

        return widget;
    }

    private static void AddRadioButton(FieldContext context, PdfArray fields, (PdfDictionary Field, PdfArray Container)? existing)
    {
        var field = context.Field;
        var document = context.Document;
        PdfDictionary group;
        if (existing is { } found)
        {
            group = found.Field;
            var isRadioGroup = group.Elements.GetName("/FT") == "/Btn"
                && (group.Elements.GetInteger("/Ff") & FlagRadio) != 0
                && group.Elements.GetArray("/Kids") is not null;
            if (!isRadioGroup)
            {
                throw new PdfException(F("Ein Formularfeld mit dem Namen „{0}“ ist bereits vorhanden.", "A form field named “{0}” already exists.", field.Name));
            }
        }
        else
        {
            group = new PdfDictionary(document);
            document.Internals.AddObject(group);
            group.Elements["/FT"] = new PdfName("/Btn");
            group.Elements["/T"] = PdfSharpBridge.Text(field.Name);
            group.Elements["/Ff"] = new PdfInteger(FlagRadio | FlagNoToggleToOff | (field.IsReadOnly ? FlagReadOnly : 0) | (field.IsRequired ? FlagRequired : 0));
            group.Elements["/V"] = new PdfName("/Off");
            group.Elements["/DA"] = new PdfString("/ZaDb 0 Tf 0 g");
            if (!string.IsNullOrEmpty(field.Tooltip))
            {
                group.Elements["/TU"] = PdfSharpBridge.Text(field.Tooltip);
            }

            group.Elements["/Kids"] = new PdfArray(document);
            fields.Elements.Add(group.Reference!);
        }

        var kids = group.Elements.GetArray("/Kids")!;
        var usedStates = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in kids.Elements)
        {
            if ((item is PdfReference reference ? reference.Value : item) is PdfDictionary kid)
            {
                foreach (var state in OnStates(kid))
                {
                    usedStates.Add(state);
                }
            }
        }

        var onState = field.ExportValue is { Length: > 0 }
            ? StateName(field.ExportValue, "Option")
            : Enumerable.Range(1, 1000).Select(i => $"/Option{i}").First(name => !usedStates.Contains(name));
        if (usedStates.Contains(onState))
        {
            throw new PdfException(F("Die Optionsschaltfläche „{0}“ gibt es in der Gruppe „{1}“ bereits.", "The radio button “{0}” already exists in the group “{1}”.", onState.TrimStart('/'), field.Name));
        }

        var widget = NewWidget(context);
        widget.Elements["/Parent"] = group.Reference;
        SetCharacteristics(context, widget, "l");
        SetOnOffAppearance(context, widget, onState, FieldAppearances.RadioButton(context.Width, context.Height, true), FieldAppearances.RadioButton(context.Width, context.Height, false));
        widget.Elements["/AS"] = new PdfName("/Off");
        if (field.IsChecked)
        {
            foreach (var item in kids.Elements)
            {
                if ((item is PdfReference reference ? reference.Value : item) is PdfDictionary kid)
                {
                    kid.Elements["/AS"] = new PdfName("/Off");
                }
            }

            widget.Elements["/AS"] = new PdfName(onState);
            group.Elements["/V"] = new PdfName(onState);
        }

        kids.Elements.Add(widget.Reference!);
        AddToAnnots(context.Page, widget);
    }

    private static PdfDictionary NewWidget(FieldContext context)
    {
        var document = context.Document;
        var widget = new PdfDictionary(document);
        document.Internals.AddObject(widget);
        widget.Elements["/Type"] = new PdfName("/Annot");
        widget.Elements["/Subtype"] = new PdfName("/Widget");
        var user = context.Geometry.RectToUser(context.Rect);
        widget.Elements["/Rect"] = new PdfArray(document, new PdfReal(user.Left), new PdfReal(user.Bottom), new PdfReal(user.Right), new PdfReal(user.Top));
        widget.Elements["/F"] = new PdfInteger(AnnotationFlagPrint);
        widget.Elements["/P"] = context.Page.Reference;
        var border = new PdfDictionary(document);
        border.Elements["/W"] = new PdfInteger(1);
        border.Elements["/S"] = new PdfName("/S");
        widget.Elements["/BS"] = border;
        return widget;
    }

    /// <summary>Sets /MK: border colour, rotation (so the field reads upright on rotated pages) and caption.</summary>
    private static void SetCharacteristics(FieldContext context, PdfDictionary widget, string? caption)
    {
        var document = context.Document;
        var characteristics = new PdfDictionary(document);
        characteristics.Elements["/BC"] = new PdfArray(document, new PdfReal(0.4), new PdfReal(0.4), new PdfReal(0.4));
        if (context.Field.Kind == PdfNewFieldKind.PushButton)
        {
            characteristics.Elements["/BG"] = new PdfArray(document, new PdfReal(0.85), new PdfReal(0.85), new PdfReal(0.85));
        }

        if (context.Geometry.RotationDegrees != 0)
        {
            characteristics.Elements["/R"] = new PdfInteger(context.Geometry.RotationDegrees);
        }

        if (!string.IsNullOrEmpty(caption))
        {
            characteristics.Elements["/CA"] = PdfSharpBridge.Text(caption);
        }

        widget.Elements["/MK"] = characteristics;
    }

    private static void SetOnOffAppearance(FieldContext context, PdfDictionary widget, string onState, string onContent, string offContent)
    {
        SetOnOffAppearance(context.Document, context.AcroForm, widget, context.Width, context.Height, context.Geometry.QuarterTurns, onState, onContent, offContent);
    }

    private static void SetOnOffAppearance(PdfDocument document, PdfDictionary acroForm, PdfDictionary widget, double width, double height, int quarterTurns,
        string onState, string onContent, string offContent)
    {
        var states = new PdfDictionary(document);
        states.Elements[onState] = CreateAppearanceStream(document, acroForm, width, height, quarterTurns, onContent).Reference;
        states.Elements["/Off"] = CreateAppearanceStream(document, acroForm, width, height, quarterTurns, offContent).Reference;
        var appearance = new PdfDictionary(document);
        appearance.Elements["/N"] = states;
        widget.Elements["/AP"] = appearance;
    }

    /// <summary>A form XObject with BBox = field size as the reader sees it, rotated with the page rotation.</summary>
    private static PdfDictionary CreateAppearanceStream(FieldContext context, string content)
    {
        return CreateAppearanceStream(context.Document, context.AcroForm, context.Width, context.Height, context.Geometry.QuarterTurns, content);
    }

    /// <summary>A form XObject with BBox = <paramref name="width"/> × <paramref name="height"/>, turned by quarter turns (the widget's /MK /R).</summary>
    private static PdfDictionary CreateAppearanceStream(PdfDocument document, PdfDictionary acroForm, double width, double height, int quarterTurns, string content)
    {
        var stream = new PdfDictionary(document);
        document.Internals.AddObject(stream);
        stream.Elements["/Type"] = new PdfName("/XObject");
        stream.Elements["/Subtype"] = new PdfName("/Form");
        stream.Elements["/BBox"] = new PdfArray(document, new PdfReal(0), new PdfReal(0), new PdfReal(width), new PdfReal(height));
        var matrix = (((quarterTurns % 4) + 4) % 4) switch
        {
            1 => new[] { 0, 1, -1, 0 },
            2 => new[] { -1, 0, 0, -1 },
            3 => new[] { 0, -1, 1, 0 },
            _ => null,
        };
        if (matrix is not null)
        {
            stream.Elements["/Matrix"] = new PdfArray(document, matrix.Select(v => (PdfItem)new PdfInteger(v)).Append(new PdfInteger(0)).Append(new PdfInteger(0)).ToArray());
        }

        var resources = new PdfDictionary(document);
        resources.Elements["/Font"] = GetFontResources(acroForm);
        stream.Elements["/Resources"] = resources;
        stream.CreateStream(Encoding.ASCII.GetBytes(content));
        return stream;
    }

    /// <summary>How a field looks apart from its place: what <see cref="NormalAppearance"/> draws.</summary>
    private sealed record FieldLook(PdfNewFieldKind Kind, string Value, double FontSize, IReadOnlyList<string>? Options = null, int SelectedIndex = -1, bool IsEditable = false);

    /// <summary>
    /// The normal appearance of text fields, combo and list boxes, signature fields and push buttons (check boxes and radio buttons have on/off
    /// states). One drawing for new, moved and changed fields.
    /// </summary>
    private static string? NormalAppearance(FieldLook look, double width, double height)
    {
        var multiline = look.Kind == PdfNewFieldKind.MultilineText;
        var fontSize = look.FontSize > 0 ? look.FontSize : FieldAppearances.AutoFontSize(height, multiline);
        return look.Kind switch
        {
            PdfNewFieldKind.Text or PdfNewFieldKind.MultilineText => FieldAppearances.TextField(width, height, look.Value, fontSize, multiline),
            PdfNewFieldKind.ComboBox => FieldAppearances.TextField(width, height, look.SelectedIndex >= 0 || look.IsEditable ? look.Value : string.Empty, fontSize, false),
            PdfNewFieldKind.ListBox => FieldAppearances.ListBox(width, height, look.Options ?? [], look.SelectedIndex, look.FontSize > 0 ? look.FontSize : 10),
            PdfNewFieldKind.Signature => FieldAppearances.Border(width, height),
            PdfNewFieldKind.PushButton => FieldAppearances.PushButton(width, height, look.Value, look.FontSize > 0 ? look.FontSize : Math.Clamp((height - 4) * 0.6, 4, 12)),
            _ => null,
        };
    }

    // AcroForm plumbing -------------------------------------------------------------------

    private static PdfDictionary GetOrCreateAcroForm(PdfDocument document)
    {
        var catalog = document.Internals.Catalog;
        var acroForm = catalog.Elements.GetDictionary("/AcroForm");
        if (acroForm is null)
        {
            acroForm = new PdfDictionary(document);
            document.Internals.AddObject(acroForm);
            catalog.Elements["/AcroForm"] = acroForm.Reference;
        }

        if (!acroForm.Elements.ContainsKey("/DA"))
        {
            acroForm.Elements["/DA"] = new PdfString("/Helv 0 Tf 0 g");
        }

        var resources = acroForm.Elements.GetDictionary("/DR");
        if (resources is null)
        {
            resources = new PdfDictionary(document);
            acroForm.Elements["/DR"] = resources;
        }

        var fonts = resources.Elements.GetDictionary("/Font");
        if (fonts is null)
        {
            fonts = new PdfDictionary(document);
            resources.Elements["/Font"] = fonts;
        }

        if (!fonts.Elements.ContainsKey("/Helv"))
        {
            fonts.Elements["/Helv"] = CreateStandardFont(document, "/Helvetica", "/WinAnsiEncoding").Reference;
        }

        if (!fonts.Elements.ContainsKey("/ZaDb"))
        {
            fonts.Elements["/ZaDb"] = CreateStandardFont(document, "/ZapfDingbats", null).Reference;
        }

        return acroForm;
    }

    private static PdfDictionary GetFontResources(PdfDictionary acroForm)
    {
        var fonts = acroForm.Elements.GetDictionary("/DR")!.Elements.GetDictionary("/Font")!;
        var copy = new PdfDictionary(acroForm.Owner);
        copy.Elements["/Helv"] = fonts.Elements["/Helv"];
        copy.Elements["/ZaDb"] = fonts.Elements["/ZaDb"];
        return copy;
    }

    private static PdfDictionary CreateStandardFont(PdfDocument document, string baseFont, string? encoding)
    {
        var font = new PdfDictionary(document);
        document.Internals.AddObject(font);
        font.Elements["/Type"] = new PdfName("/Font");
        font.Elements["/Subtype"] = new PdfName("/Type1");
        font.Elements["/BaseFont"] = new PdfName(baseFont);
        if (encoding is not null)
        {
            font.Elements["/Encoding"] = new PdfName(encoding);
        }

        return font;
    }

    private static PdfArray GetOrCreateArray(PdfDictionary dictionary, string key, PdfDocument document)
    {
        var array = dictionary.Elements.GetArray(key);
        if (array is null)
        {
            array = new PdfArray(document);
            dictionary.Elements[key] = array;
        }

        return array;
    }

    private static void AddToAnnots(PdfPage page, PdfDictionary widget)
    {
        GetOrCreateArray(page, "/Annots", page.Owner).Elements.Add(widget.Reference!);
    }

    /// <summary>Finds a field by fully qualified name; returns it with the array that contains it.</summary>
    private static (PdfDictionary Field, PdfArray Container)? FindField(PdfArray fields, string fullName)
    {
        return FindField(fields, fullName, string.Empty, 0);
    }

    private static (PdfDictionary Field, PdfArray Container)? FindField(PdfArray container, string fullName, string prefix, int depth)
    {
        if (depth > 32)
        {
            return null;
        }

        foreach (var item in container.Elements)
        {
            if ((item is PdfReference reference ? reference.Value : item) is not PdfDictionary field)
            {
                continue;
            }

            var partial = field.Elements.GetString("/T");
            if (partial.Length == 0)
            {
                continue;
            }

            var name = prefix.Length == 0 ? partial : prefix + "." + partial;
            if (string.Equals(name, fullName, StringComparison.Ordinal))
            {
                return (field, container);
            }

            if (field.Elements.GetArray("/Kids") is { } kids && fullName.StartsWith(name + ".", StringComparison.Ordinal))
            {
                var found = FindField(kids, fullName, name, depth + 1);
                if (found is not null)
                {
                    return found;
                }
            }
        }

        return null;
    }

    private static void CollectWidgets(PdfDictionary field, HashSet<PdfDictionary> widgets, int depth)
    {
        if (depth > 32)
        {
            return;
        }

        var kids = field.Elements.GetArray("/Kids");
        if (kids is null)
        {
            widgets.Add(field);
            return;
        }

        foreach (var item in kids.Elements)
        {
            if ((item is PdfReference reference ? reference.Value : item) is PdfDictionary kid)
            {
                CollectWidgets(kid, widgets, depth + 1);
            }
        }
    }

    private static void RemoveFromArray(PdfArray container, PdfDictionary field)
    {
        for (var i = container.Elements.Count - 1; i >= 0; i--)
        {
            var item = container.Elements[i];
            if (ReferenceEquals(item is PdfReference reference ? reference.Value : item, field))
            {
                container.Elements.RemoveAt(i);
            }
        }
    }

    private static IEnumerable<string> OnStates(PdfDictionary widget)
    {
        var normal = widget.Elements.GetDictionary("/AP")?.Elements.GetDictionary("/N");
        return normal is null ? [] : normal.Elements.Keys.Where(key => key != "/Off");
    }

    /// <summary>A PDF name for a check box / radio state (characters outside A-Z, a-z, 0-9 are replaced).</summary>
    private static string StateName(string? value, string fallback)
    {
        var text = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        var builder = new StringBuilder("/");
        foreach (var c in text)
        {
            builder.Append(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_');
        }

        return builder.ToString();
    }

    private static void ValidateFieldName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new PdfException(T("Das Formularfeld braucht einen Namen.", "The form field needs a name."));
        }

        if (name.Contains('.', StringComparison.Ordinal))
        {
            throw new PdfException(T("Der Name eines Formularfelds darf keinen Punkt enthalten.", "The name of a form field can’t contain a period."));
        }
    }
}
