using System.Globalization;
using System.Text.RegularExpressions;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using ThixPdf.Pdf.Internal;

namespace ThixPdf.Pdf;

/// <summary>
/// Changing form fields after they were created (PDFsharp): place and size, properties, copies. Appearances are drawn by the same code as
/// <see cref="AddFormField"/>, so changed fields look exactly like new ones; a widget keeps its orientation (/MK /R) when it is moved.
/// <para>
/// Widgets are addressed like PDFium addresses them: <see cref="PdfFormField.AnnotationIndex"/> is the position in the page's /Annots array,
/// which the PDFium save that every tool starts with keeps.
/// </para>
/// </summary>
public static partial class PdfDocumentTools
{
    /// <summary>
    /// Moves or resizes one widget of a form field – the annotation <paramref name="annotationIndex"/> of page <paramref name="pageIndex"/> (the index
    /// PDFium reports as <see cref="PdfFormField.AnnotationIndex"/>) – to <paramref name="rect"/> (display space) and draws its appearance anew (value,
    /// border, check mark … as <see cref="AddFormField"/> draws them). The value stays. A signed signature field keeps its appearance.
    /// </summary>
    public static byte[] SetFormFieldRect(byte[] pdf, int pageIndex, int annotationIndex, PdfRect rect, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        rect = rect.Normalize();
        if (rect.IsEmpty)
        {
            throw new ArgumentException("The field rectangle must not be empty.", nameof(rect));
        }

        var (normalized, geometry, _) = PdfSharpBridge.Normalize(pdf, password, pageIndex);
        using var document = PdfSharpBridge.OpenForModify(normalized);
        var acroForm = GetOrCreateAcroForm(document);
        var widget = GetWidget(document.Pages[pageIndex], annotationIndex);
        var user = geometry.RectToUser(rect);
        widget.Elements["/Rect"] = new PdfArray(document, new PdfReal(user.Left), new PdfReal(user.Bottom), new PdfReal(user.Right), new PdfReal(user.Top));
        RedrawWidget(document, acroForm, FieldOf(widget), widget);
        return PdfSharpBridge.Save(document);
    }

    /// <summary>
    /// Changes the properties of a field (all its widgets): name, tool tip, required, read-only, font size, length, several lines, options, free text,
    /// several choices – and draws its appearances anew. The value stays where it still fits: a text longer than the new length is shortened, a
    /// choice no longer among the options is cleared (an editable combo box keeps free text). Properties that do not apply to the kind of field are
    /// ignored. A new name that another field already has throws a <see cref="PdfException"/>.
    /// </summary>
    public static byte[] UpdateFormField(byte[] pdf, string fieldName, PdfFieldProperties properties, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentException.ThrowIfNullOrEmpty(fieldName);
        ArgumentNullException.ThrowIfNull(properties);
        ValidateFieldName(properties.Name);
        if (properties.MaxLength < 0 || !(properties.FontSize >= 0) || properties.FontSize > 1000)
        {
            throw new ArgumentOutOfRangeException(nameof(properties), "The length and the font size must not be negative.");
        }

        var normalized = PdfSharpBridge.Normalize(pdf, password);
        using var document = PdfSharpBridge.OpenForModify(normalized);
        var acroForm = GetOrCreateAcroForm(document);
        var fields = GetOrCreateArray(acroForm, "/Fields", document);
        var (field, _) = FindField(fields, fieldName) ?? throw new PdfException(F("Das Formularfeld „{0}“ wurde nicht gefunden.", "The form field “{0}” was not found.", fieldName));

        // Name: the last part of the fully qualified name.
        var dot = fieldName.LastIndexOf('.');
        var newFullName = dot < 0 ? properties.Name : fieldName[..(dot + 1)] + properties.Name;
        if (!string.Equals(newFullName, fieldName, StringComparison.Ordinal) && FindField(fields, newFullName) is not null)
        {
            throw new PdfException(F("Ein Formularfeld mit dem Namen „{0}“ ist bereits vorhanden.", "A form field named “{0}” already exists.", properties.Name));
        }

        field.Elements["/T"] = PdfSharpBridge.Text(properties.Name);
        if (string.IsNullOrEmpty(properties.Tooltip))
        {
            field.Elements.Remove("/TU");
        }
        else
        {
            field.Elements["/TU"] = PdfSharpBridge.Text(properties.Tooltip);
        }

        var kind = KindOf(field);
        var flags = SetFlag(SetFlag(FlagsOf(field), FlagReadOnly, properties.IsReadOnly), FlagRequired, properties.IsRequired);
        switch (kind)
        {
            case PdfNewFieldKind.Text or PdfNewFieldKind.MultilineText:
                flags = SetFlag(flags, FlagMultiline, properties.IsMultiline);
                UpdateTextLength(field, properties.MaxLength);
                break;
            case PdfNewFieldKind.ComboBox:
                flags = SetFlag(flags, FlagEdit, properties.IsEditable);
                UpdateOptions(document, field, properties.Options ?? [], keepFreeText: properties.IsEditable, multiSelect: false, isList: false);
                break;
            case PdfNewFieldKind.ListBox:
                flags = SetFlag(flags, FlagMultiSelect, properties.IsMultiSelect);
                UpdateOptions(document, field, properties.Options ?? [], keepFreeText: false, multiSelect: properties.IsMultiSelect, isList: true);
                break;
        }

        field.Elements["/Ff"] = new PdfInteger(flags);
        if (kind is not (PdfNewFieldKind.CheckBox or PdfNewFieldKind.RadioButton or PdfNewFieldKind.Signature))
        {
            var appearance = SetDefaultFontSize(DefaultAppearance(field, acroForm), properties.FontSize);
            field.Elements["/DA"] = new PdfString(appearance);
            var ownWidgets = new HashSet<PdfDictionary>();
            CollectWidgets(field, ownWidgets, 0);
            foreach (var widget in ownWidgets.Where(w => !ReferenceEquals(w, field) && w.Elements.ContainsKey("/DA")))
            {
                widget.Elements["/DA"] = new PdfString(appearance);
            }
        }

        var widgets = new HashSet<PdfDictionary>();
        CollectWidgets(field, widgets, 0);
        foreach (var widget in widgets)
        {
            RedrawWidget(document, acroForm, field, widget);
        }

        return PdfSharpBridge.Save(document);
    }

    /// <summary>
    /// A copy of the field of a widget (kind, options, flags, font size, tool tip, length; not the value) named <paramref name="newName"/> at
    /// <paramref name="rect"/> of page <paramref name="targetPageIndex"/>, drawn like <see cref="AddFormField"/> draws a new field (upright for the
    /// reader of the target page's rotation). A radio button copied under its own group name becomes another button of the group with the next
    /// export value ("Option1" → "Option2", "Herr" → "Herr2"); under another name it starts a new group. A check box keeps its export value.
    /// </summary>
    public static byte[] DuplicateFormField(byte[] pdf, int pageIndex, int annotationIndex, string newName, int targetPageIndex, PdfRect rect, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ValidateFieldName(newName);
        rect = rect.Normalize();
        if (rect.IsEmpty)
        {
            throw new ArgumentException("The field rectangle must not be empty.", nameof(rect));
        }

        var (normalized, geometry, pageCount) = PdfSharpBridge.Normalize(pdf, password, targetPageIndex);
        if (pageIndex < 0 || pageIndex >= pageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex), pageIndex, $"The document has {pageCount} page(s).");
        }

        using var document = PdfSharpBridge.OpenForModify(normalized);
        var acroForm = GetOrCreateAcroForm(document);
        var fields = GetOrCreateArray(acroForm, "/Fields", document);
        var widget = GetWidget(document.Pages[pageIndex], annotationIndex);
        var field = FieldOf(widget);
        var kind = KindOf(field);
        var flags = FlagsOf(field);
        var onState = OnStates(widget).FirstOrDefault()?.TrimStart('/');
        var existing = FindField(fields, newName);
        var exportValue = kind switch
        {
            PdfNewFieldKind.CheckBox => onState,
            PdfNewFieldKind.RadioButton when existing is { } group && ReferenceEquals(group.Field, field) => NextExportValue(field, onState),
            PdfNewFieldKind.RadioButton => onState,
            _ => null,
        };
        var copy = new PdfNewField
        {
            PageIndex = targetPageIndex,
            Rect = rect,
            Kind = kind,
            Name = newName,
            Options = kind is PdfNewFieldKind.ComboBox or PdfNewFieldKind.ListBox ? OptionsOf(field) : [],
            FontSize = kind is PdfNewFieldKind.CheckBox or PdfNewFieldKind.RadioButton ? 0 : FontSizeOf(DefaultAppearance(field, acroForm)),
            IsRequired = (flags & FlagRequired) != 0,
            IsReadOnly = (flags & FlagReadOnly) != 0,
            MaxLength = kind is PdfNewFieldKind.Text or PdfNewFieldKind.MultilineText ? (int)Number(Inherited(field, "/MaxLen")) : 0,
            Tooltip = TextOf(Inherited(field, "/TU")),
            ExportValue = exportValue,
            IsEditable = kind == PdfNewFieldKind.ComboBox && (flags & FlagEdit) != 0,
            IsMultiSelect = kind == PdfNewFieldKind.ListBox && (flags & FlagMultiSelect) != 0,
            DefaultValue = kind == PdfNewFieldKind.PushButton ? TextOf(Characteristics(widget)?.Elements["/CA"]) : null,
        };

        var context = new FieldContext(document, document.Pages[targetPageIndex], acroForm, geometry, rect, copy);
        if (kind == PdfNewFieldKind.RadioButton)
        {
            AddRadioButton(context, fields, existing);
        }
        else
        {
            if (existing is not null)
            {
                throw new PdfException(F("Ein Formularfeld mit dem Namen „{0}“ ist bereits vorhanden.", "A form field named “{0}” already exists.", newName));
            }

            var newWidget = CreateFieldWidget(context);
            fields.Elements.Add(newWidget.Reference!);
            AddToAnnots(context.Page, newWidget);
        }

        return PdfSharpBridge.Save(document);
    }

    // Reading existing fields ----------------------------------------------------------------

    /// <summary>The widget at a position of the page's /Annots array.</summary>
    private static PdfDictionary GetWidget(PdfPage page, int annotationIndex)
    {
        var annots = page.Elements.GetArray("/Annots");
        var count = annots?.Elements.Count ?? 0;
        if (annotationIndex < 0 || annotationIndex >= count)
        {
            throw new ArgumentOutOfRangeException(nameof(annotationIndex), annotationIndex, "There is no annotation with this index.");
        }

        if (Resolve(annots!.Elements[annotationIndex]) is not PdfDictionary widget || widget.Elements.GetName("/Subtype") != "/Widget")
        {
            throw new ArgumentException("The annotation is not a form field.", nameof(annotationIndex));
        }

        return widget;
    }

    /// <summary>The field a widget belongs to: itself (merged field and widget) or its parent.</summary>
    private static PdfDictionary FieldOf(PdfDictionary widget)
    {
        if (widget.Elements.ContainsKey("/T") || widget.Elements.ContainsKey("/FT"))
        {
            return widget;
        }

        return Resolve(widget.Elements["/Parent"]) as PdfDictionary ?? widget;
    }

    private static PdfNewFieldKind KindOf(PdfDictionary field)
    {
        var flags = FlagsOf(field);
        return (Inherited(field, "/FT") as PdfName)?.Value switch
        {
            "/Tx" => (flags & FlagMultiline) != 0 ? PdfNewFieldKind.MultilineText : PdfNewFieldKind.Text,
            "/Ch" => (flags & FlagCombo) != 0 ? PdfNewFieldKind.ComboBox : PdfNewFieldKind.ListBox,
            "/Btn" => (flags & FlagPushButton) != 0 ? PdfNewFieldKind.PushButton : (flags & FlagRadio) != 0 ? PdfNewFieldKind.RadioButton : PdfNewFieldKind.CheckBox,
            "/Sig" => PdfNewFieldKind.Signature,
            _ => throw new PdfException(T("Diese Art von Formularfeld kann nicht bearbeitet werden.", "This kind of form field can’t be edited.")),
        };
    }

    private static int FlagsOf(PdfDictionary field) => (int)Number(Inherited(field, "/Ff"));

    private static int SetFlag(int flags, int flag, bool on) => on ? flags | flag : flags & ~flag;

    /// <summary>An attribute of the field or of the nearest ancestor that has it.</summary>
    private static PdfItem? Inherited(PdfDictionary dictionary, string key)
    {
        var current = dictionary;
        for (var depth = 0; current is not null && depth < 32; depth++)
        {
            if (current.Elements.ContainsKey(key))
            {
                return Resolve(current.Elements[key]);
            }

            current = Resolve(current.Elements["/Parent"]) as PdfDictionary;
        }

        return null;
    }

    private static PdfItem? Resolve(PdfItem? item) => item is PdfReference reference ? reference.Value : item;

    private static double Number(PdfItem? item) => item switch
    {
        PdfInteger integer => integer.Value,
        PdfReal real => real.Value,
        PdfLongInteger longInteger => longInteger.Value,
        _ => 0,
    };

    private static string? TextOf(PdfItem? item) => Resolve(item) switch
    {
        PdfString text => text.Value,
        PdfName name => name.Value.TrimStart('/'),
        _ => null,
    };

    /// <summary>The values of a field (/V: a string, a name or an array of strings).</summary>
    private static List<string> ValuesOf(PdfDictionary field)
    {
        return Inherited(field, "/V") switch
        {
            PdfArray array => array.Elements.Select(TextOf).OfType<string>().ToList(),
            var single when TextOf(single) is { } text => [text],
            _ => [],
        };
    }

    /// <summary>The shown texts of the options (/Opt: strings or [export, shown] pairs).</summary>
    private static List<string> OptionsOf(PdfDictionary field)
    {
        if (Inherited(field, "/Opt") is not PdfArray options)
        {
            return [];
        }

        return options.Elements.Select(item => Resolve(item) switch
        {
            PdfArray pair when pair.Elements.Count > 1 => TextOf(pair.Elements[1]) ?? string.Empty,
            PdfArray pair when pair.Elements.Count == 1 => TextOf(pair.Elements[0]) ?? string.Empty,
            var other => TextOf(other) ?? string.Empty,
        }).ToList();
    }

    /// <summary>The export values of the options (the first of a pair).</summary>
    private static List<string> OptionValuesOf(PdfDictionary field)
    {
        if (Inherited(field, "/Opt") is not PdfArray options)
        {
            return [];
        }

        return options.Elements.Select(item => Resolve(item) switch
        {
            PdfArray pair when pair.Elements.Count > 0 => TextOf(pair.Elements[0]) ?? string.Empty,
            var other => TextOf(other) ?? string.Empty,
        }).ToList();
    }

    private static string DefaultAppearance(PdfDictionary field, PdfDictionary acroForm)
    {
        return TextOf(Inherited(field, "/DA")) ?? TextOf(acroForm.Elements["/DA"]) ?? "/Helv 0 Tf 0 g";
    }

    private static double FontSizeOf(string defaultAppearance)
    {
        var match = FontSizePattern().Match(defaultAppearance);
        return match.Success && double.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var size) && size > 0 ? size : 0;
    }

    private static string SetDefaultFontSize(string defaultAppearance, double fontSize)
    {
        var size = FieldAppearances.F(Math.Max(0, fontSize));
        return FontSizePattern().IsMatch(defaultAppearance)
            ? FontSizePattern().Replace(defaultAppearance, match => match.Groups[1].Value + size + match.Groups[3].Value, 1)
            : $"/Helv {size} Tf " + defaultAppearance;
    }

    private static PdfDictionary? Characteristics(PdfDictionary widget) => Resolve(widget.Elements["/MK"]) as PdfDictionary;

    /// <summary>The widget's orientation: /MK /R in quarter turns.</summary>
    private static int QuarterTurnsOf(PdfDictionary widget)
    {
        var degrees = (int)Number(Resolve(Characteristics(widget)?.Elements["/R"]));
        return ((degrees / 90 % 4) + 4) % 4;
    }

    /// <summary>The size of the widget as its reader sees it (its /Rect, turned by /MK /R).</summary>
    private static (double Width, double Height) SizeOf(PdfDictionary widget)
    {
        var rect = Resolve(widget.Elements["/Rect"]) as PdfArray;
        double Value(int index) => rect is not null && index < rect.Elements.Count ? Number(Resolve(rect.Elements[index])) : 0;
        var width = Math.Abs(Value(2) - Value(0));
        var height = Math.Abs(Value(3) - Value(1));
        return QuarterTurnsOf(widget) % 2 == 1 ? (height, width) : (width, height);
    }

    // Changing -------------------------------------------------------------------------------

    /// <summary>Draws the appearance of a widget anew from its field's value and properties, like <see cref="AddFormField"/> draws it.</summary>
    private static void RedrawWidget(PdfDocument document, PdfDictionary acroForm, PdfDictionary field, PdfDictionary widget)
    {
        var kind = KindOf(field);
        var (width, height) = SizeOf(widget);
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var turns = QuarterTurnsOf(widget);
        switch (kind)
        {
            case PdfNewFieldKind.CheckBox or PdfNewFieldKind.RadioButton:
                var onState = OnStates(widget).FirstOrDefault() ?? (kind == PdfNewFieldKind.CheckBox ? "/Ja" : "/Option1");
                var isCheckBox = kind == PdfNewFieldKind.CheckBox;
                SetOnOffAppearance(document, acroForm, widget, width, height, turns, onState,
                    isCheckBox ? FieldAppearances.CheckBox(width, height, true) : FieldAppearances.RadioButton(width, height, true),
                    isCheckBox ? FieldAppearances.CheckBox(width, height, false) : FieldAppearances.RadioButton(width, height, false));
                if (!widget.Elements.ContainsKey("/AS"))
                {
                    widget.Elements["/AS"] = new PdfName("/Off");
                }

                return;
            case PdfNewFieldKind.Signature when Inherited(field, "/V") is not null:
                // A signed field keeps the appearance of its signature.
                return;
        }

        var values = ValuesOf(field);
        var value = values.FirstOrDefault() ?? string.Empty;
        var options = OptionsOf(field);
        var selected = kind switch
        {
            PdfNewFieldKind.ListBox when Inherited(field, "/I") is PdfArray indices && indices.Elements.Count > 0 => (int)Number(Resolve(indices.Elements[0])),
            PdfNewFieldKind.ListBox or PdfNewFieldKind.ComboBox => IndexOfValue(field, value),
            _ => -1,
        };
        if (kind == PdfNewFieldKind.ComboBox && selected >= 0)
        {
            value = options[selected];
        }

        if (kind == PdfNewFieldKind.PushButton)
        {
            value = TextOf(Characteristics(widget)?.Elements["/CA"]) ?? string.Empty;
        }

        var look = new FieldLook(kind, value, FontSizeOf(DefaultAppearance(field, acroForm)), options, selected, (FlagsOf(field) & FlagEdit) != 0);
        var normal = NormalAppearance(look, width, height);
        if (normal is null)
        {
            return;
        }

        var appearance = new PdfDictionary(document);
        appearance.Elements["/N"] = CreateAppearanceStream(document, acroForm, width, height, turns, normal).Reference;
        widget.Elements["/AP"] = appearance;
    }

    /// <summary>The index of a value among the options (by export value, then by shown text); -1 if it is none of them.</summary>
    private static int IndexOfValue(PdfDictionary field, string value)
    {
        var index = OptionValuesOf(field).IndexOf(value);
        return index >= 0 ? index : OptionsOf(field).IndexOf(value);
    }

    private static void UpdateTextLength(PdfDictionary field, int maxLength)
    {
        if (maxLength <= 0)
        {
            field.Elements.Remove("/MaxLen");
            return;
        }

        field.Elements["/MaxLen"] = new PdfInteger(maxLength);
        foreach (var key in new[] { "/V", "/DV" })
        {
            if (TextOf(field.Elements[key]) is { } text && text.Length > maxLength)
            {
                field.Elements[key] = PdfSharpBridge.Text(text[..maxLength]);
            }
        }
    }

    /// <summary>New options; values no longer among them are cleared (an editable combo box keeps free text), /I follows.</summary>
    private static void UpdateOptions(PdfDocument document, PdfDictionary field, IReadOnlyList<string> options, bool keepFreeText, bool multiSelect, bool isList)
    {
        var newOptions = new PdfArray(document);
        foreach (var option in options)
        {
            newOptions.Elements.Add(PdfSharpBridge.Text(option));
        }

        field.Elements["/Opt"] = newOptions;
        var values = ValuesOf(field);
        var kept = values.Where(value => options.Contains(value, StringComparer.Ordinal) || (keepFreeText && value.Length > 0)).ToList();
        if (!multiSelect && kept.Count > 1)
        {
            kept = [kept[0]];
        }

        if (kept.Count == 0)
        {
            field.Elements.Remove("/V");
        }
        else if (kept.Count == 1)
        {
            field.Elements["/V"] = PdfSharpBridge.Text(kept[0]);
        }
        else
        {
            field.Elements["/V"] = new PdfArray(document, kept.Select(value => (PdfItem)PdfSharpBridge.Text(value)).ToArray());
        }

        if (TextOf(field.Elements["/DV"]) is { } defaultValue && !options.Contains(defaultValue, StringComparer.Ordinal) && !keepFreeText)
        {
            field.Elements.Remove("/DV");
        }

        var indices = kept.Select(value => options.ToList().IndexOf(value)).Where(index => index >= 0).Order().ToList();
        if (isList && indices.Count > 0)
        {
            field.Elements["/I"] = new PdfArray(document, indices.Select(index => (PdfItem)new PdfInteger(index)).ToArray());
        }
        else
        {
            field.Elements.Remove("/I");
        }
    }

    /// <summary>The next export value of a radio group after <paramref name="onState"/>: its number counted up, or a number appended.</summary>
    private static string NextExportValue(PdfDictionary group, string? onState)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var widgets = new HashSet<PdfDictionary>();
        CollectWidgets(group, widgets, 0);
        foreach (var widget in widgets)
        {
            foreach (var state in OnStates(widget))
            {
                used.Add(state.TrimStart('/'));
            }
        }

        var match = TrailingNumberPattern().Match(string.IsNullOrEmpty(onState) ? "Option1" : onState);
        var stem = match.Groups[1].Value;
        var number = match.Groups[2].Success && int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 1;
        for (var candidate = number + 1; candidate < number + 10_000; candidate++)
        {
            var value = stem + candidate.ToString(CultureInfo.InvariantCulture);
            if (!used.Contains(value))
            {
                return value;
            }
        }

        throw new PdfException(T("Die Gruppe hat zu viele Optionsschaltflächen.", "The group has too many radio buttons."));
    }

    [GeneratedRegex(@"(/[^\s/]+\s+)([-+]?[0-9.]+)(\s+Tf)")]
    private static partial Regex FontSizePattern();

    [GeneratedRegex(@"^(.*?)([0-9]+)?$")]
    private static partial Regex TrailingNumberPattern();
}
