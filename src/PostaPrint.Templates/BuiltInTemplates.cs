using PostaPrint.Core.Geometry;
using PostaPrint.Core.Model;

namespace PostaPrint.Templates;

/// <summary>
/// Beépített sablonok. A mezőpozíciók itt adatként jönnek létre (és JSON-ba mentve szerkeszthetők);
/// a nyomtatás és az előnézet a sablon JSON-ból dolgozik, nem ebből a kódból.
/// Források: docs/forrasok-es-meresek.md.
/// </summary>
public static class BuiltInTemplates
{
    public const string PostingReceiptId = "builtin-3000220-feladoveveny";
    public const string Cn07Id = "builtin-3000400-cn07";
    public const string WindowInsertId = "builtin-window-insert-a4";
    public const string PostingReceiptUrl = "https://www.posta.hu/static/internet/download/3000220__Feladoveveny_2023-v24_kitoltheto.pdf";
    public const string Cn07Url = "https://www.posta.hu/static/internet/download/3000400.pdf";
    public const string PostingReceiptFile = "3000220.pdf";
    public const string Cn07File = "3000400.pdf";
    public static readonly DateTime VerifiedDate = new(2026, 12, 4);

    public static string EnvelopeId(string code, bool window = false) =>
        $"builtin-envelope-{code.ToLowerInvariant().Replace('/', '-')}{(window ? "-ablakos" : "")}";

    /// <summary>
    /// Beépített sablonok elemazonosítói determinisztikusak (oldal + sorszám + név), így a felhasználói
    /// felülírások és a frissítések az azonos elemekre vonatkoznak.
    /// </summary>
    private static DocumentTemplate Stabilize(DocumentTemplate t)
    {
        for (var pi = 0; pi < t.Pages.Count; pi++)
        {
            var els = t.Pages[pi].Elements;
            for (var i = 0; i < els.Count; i++)
                els[i].Id = $"p{pi}-{i:00}-{PostaPrint.Core.Text.TextNormalizer.FileSafe(els[i].Name, 24).ToLowerInvariant()}";
        }
        return t;
    }

    public static IEnumerable<DocumentTemplate> All()
    {
        foreach (var e in EnvelopeSizes.BuiltIn) yield return Envelope(e);
        foreach (var code in new[] { "DL", "C5", "C6/5" })
            yield return Envelope(EnvelopeSizes.Find(code)!, window: true);
        yield return PostingReceipt();
        yield return Cn07();
        yield return WindowInsertA4();
        yield return AddressLabel(70, 36, "builtin-label-70x36", "Címzett-etikett 70 × 36 mm");
        yield return AddressLabel(105, 74.25, "builtin-label-105x74", "Címzett-etikett 105 × 74 mm");
    }

    // ---------------------------------------------------------------- Borítékok

    /// <summary>
    /// Boríték alapértelmezett elrendezése a Helyes címzés (4.0) szerint, fekvő helyzetben:
    /// feladó a bal felső 40 mm-es sávban, bérmentesítés jobb fent 74 mm, alsó 15 mm-es kódolósáv,
    /// oldalsó 15 mm, címzett a jobb alsó címtartományban 5 mm csendes zónával, jelzések bal alul.
    /// </summary>
    public static DocumentTemplate Envelope(EnvelopeSize size, bool window = false)
    {
        var W = size.LongSideMm; var H = size.ShortSideMm;
        var large = EnvelopeSizes.IsLarge(new SizeMm(W, H));
        var small = H < 100;
        var t = new DocumentTemplate
        {
            Id = size.IsCustom ? $"envelope-{size.Code.ToLowerInvariant()}" : EnvelopeId(size.Code, window),
            Name = $"Boríték {size.DisplayName}{(window ? " – ablakos" : "")}",
            Kind = DocumentKind.Envelope,
            EnvelopeCode = size.Code,
            BuiltIn = !size.IsCustom,
            WidthMm = W,
            HeightMm = H,
            Description = "Alapértelmezett elrendezés a Magyar Posta „Helyes címzés” útmutatója (4.0, 2026. május) szerint.",
            Print = new TemplatePrintSettings { MediaType = "Envelope", PreferredTray = "Kézi adagoló" },
            Metadata = new TemplateMetadata
            {
                SourceUrl = "https://www.posta.hu/static/internet/download/HU_Helyes_cimzes_2024_08.pdf",
                OfficialFormVersion = "Helyes címzés 4.0 (2026. május)",
                LastVerified = VerifiedDate,
                NeedsVerification = size.LongSideMm < 125 || size.ShortSideMm < 85 || large,
                VerificationNote = large
                    ? "Nagyméretű küldemény: a címtartomány helyét az útmutató nem adja meg mm-ben, a sablon a szabályokból számolt (1.2.4)."
                    : size.LongSideMm < 125 ? "A boríték kisebb a gépi feldolgozható minimumnál." : "",
            },
        };

        const double franking = 74, band = 15, quiet = 5, senderBand = 40;
        t.Zones.Add(Zone(ZoneKind.Sender, "Feladó (felső 40 mm)", 0, 0, W - franking, Math.Min(senderBand, H)));
        t.Zones.Add(Zone(ZoneKind.Franking, "Bérmentesítés (74 mm)", W - franking, 0, franking, Math.Min(senderBand, H)));
        t.Zones.Add(Zone(ZoneKind.CodeBand, "Kódolósáv – szabadon (15 mm)", 0, H - band, W, band));
        t.Zones.Add(Zone(ZoneKind.SideBand, "Oldalsó sáv – szabadon (15 mm)", W - band, Math.Min(senderBand, H), band, Math.Max(0, H - band - senderBand)));

        var recipientFont = large ? 12 : small ? 10 : W < 170 ? 11 : 12;
        var senderFont = recipientFont >= 12 ? 9 : 8;
        var lineH = Units.PtToMm(recipientFont) * 1.15;

        // Címtartomány: jobb alsó rész.
        var rightLimit = W - band - quiet;
        var bottomLimit = H - band - quiet;
        var boxW = Math.Min(large ? 115 : 100, rightLimit - W * 0.40);
        var maxLines = 7;
        var boxH = Math.Min(maxLines * lineH + 1, bottomLimit - (senderBand + quiet));
        boxH = Math.Max(boxH, Math.Min(4 * lineH + 1, bottomLimit - 10));
        var boxX = rightLimit - boxW;
        var boxY = bottomLimit - boxH;
        RectMm recipientBox;
        if (window)
        {
            // Ablak: a Posta 45 × 90 mm-t ajánl, helyzetét nem rögzíti → szerkeszthető kiinduló érték a címtartományban.
            var win = new RectMm(W - band - 90 - 5, H - band - 45 - 3, 90, 45);
            t.Window = win;
            t.Zones.Add(Zone(ZoneKind.Window, "Ablak (45 × 90 mm, állítható)", win.X, win.Y, win.Width, win.Height));
            recipientBox = new RectMm(win.X + 5, win.Y + 5, win.Width - 10, win.Height - 10);
            t.Description += " Ablakos boríték: a címzett a belső címiratra kerül, a borítékra csak a feladó nyomtatható. " +
                             "A Xerox VersaLink kézikönyve ablakos boríték nyomtatását tiltja (161. o.).";
        }
        else
        {
            recipientBox = new RectMm(boxX, boxY, boxW, boxH);
        }
        t.Zones.Add(Zone(ZoneKind.Recipient, "Címtartomány", recipientBox.X, recipientBox.Y, recipientBox.Width, recipientBox.Height));
        t.Zones.Add(Zone(ZoneKind.QuietZone, "Csendes zóna (5 mm)", recipientBox.X - quiet, recipientBox.Y - quiet,
            recipientBox.Width + 2 * quiet, recipientBox.Height + 2 * quiet));

        var marksX = 10.0;
        var marksW = Math.Max(30, recipientBox.X - quiet - marksX);
        var marksH = Math.Min(28, Math.Max(12, H - band - senderBand - 6));
        var marksY = H - band - marksH - 2;
        t.Zones.Add(Zone(ZoneKind.PostalMarkings, "Postai jelzések (ragszám, sárga tértivevényjelző)", marksX, marksY, marksW, marksH));

        var page = t.Front;
        var senderW = Math.Min(W - franking - 15, 85);
        page.Elements.Add(new TemplateElement
        {
            Name = "Feladó", Type = ElementType.MultilineText, Binding = "sender.lines",
            X = 10, Y = 8, Width = senderW, Height = Math.Min(senderBand - 10, H - 20),
            FontSize = senderFont, LineSpacing = 1.15, MaxLines = 5, MinFontSize = 7,
            Condition = "option.showSender && !option.showLogo", ZIndex = 10,
        });
        page.Elements.Add(new TemplateElement
        {
            Name = "Logó", Type = ElementType.Logo, Binding = "sender.logo",
            X = 10, Y = 7, Width = 24, Height = 16, Condition = "option.showLogo", ZIndex = 5,
        });
        page.Elements.Add(new TemplateElement
        {
            Name = "Feladó (logó mellett)", Type = ElementType.MultilineText, Binding = "sender.lines",
            X = 37, Y = 8, Width = Math.Max(30, senderW - 27), Height = Math.Min(senderBand - 10, H - 20),
            FontSize = senderFont, LineSpacing = 1.15, MaxLines = 5, MinFontSize = 7,
            Condition = "option.showSender && option.showLogo", ZIndex = 10,
        });
        if (!window)
        {
            page.Elements.Add(new TemplateElement
            {
                Name = "Címzett", Type = ElementType.MultilineText, Binding = "recipient.lines",
                X = recipientBox.X, Y = recipientBox.Y, Width = recipientBox.Width, Height = recipientBox.Height,
                FontSize = recipientFont, LineSpacing = 1.15, MaxLines = maxLines, MinFontSize = 10,
                VAlign = VerticalAlign.Bottom, Condition = "option.showRecipient", ZIndex = 20,
            });
        }

        // Postai jelölések: alapértelmezésben ki vannak kapcsolva (opcionálisak).
        var my = marksY + 1;
        page.Elements.Add(new TemplateElement
        {
            Name = "Küldeményazonosító (szöveg)", Type = ElementType.TrackingId, Binding = "tracking.formatted",
            X = marksX, Y = my, Width = marksW, Height = 5, FontSize = 10,
            Condition = "tracking.number && option.postalMarks", ZIndex = 30,
        });
        page.Elements.Add(new TemplateElement
        {
            Name = "Küldeményazonosító vonalkód (csak engedéllyel)", Type = ElementType.Barcode, Binding = "tracking.number",
            X = marksX, Y = my + 5.5, Width = Math.Min(marksW, 60), Height = 12,
            Condition = "tracking.number && option.barcodeAllowed && option.postalMarks", ZIndex = 30,
        });
        var markText = new[]
        {
            ("Ajánlott jelölés", "Ajánlott", "service.registered"),
            ("Tértivevény jelölés", "Tértivevény", "service.returnReceipt"),
            ("Elsőbbségi jelölés", "Elsőbbségi", "service.priority"),
            ("Saját kézbe jelölés", "Saját kézbe", "service.personal"),
        };
        var ty = marksY + marksH - 4.5;
        var tx = marksX;
        foreach (var (name, text, flag) in markText)
        {
            page.Elements.Add(new TemplateElement
            {
                Name = name, Type = ElementType.StaticText, Text = text, X = tx, Y = ty, Width = 24, Height = 4.5,
                FontSize = 9, Condition = $"{flag} && option.postalMarks", ZIndex = 30,
            });
            tx += 25;
            if (tx + 24 > marksX + marksW) { tx = marksX; ty -= 5; }
        }
        return Stabilize(t);
    }

    // ---------------------------------------------------------------- Feladóvevény (3000220)

    public static DocumentTemplate PostingReceipt()
    {
        const double ox = 64.42, oy = 45.11;
        var t = new DocumentTemplate
        {
            Id = PostingReceiptId,
            Name = "Könyvelt küldemény feladóvevénye (3000220)",
            Kind = DocumentKind.PostingReceipt,
            BuiltIn = true,
            WidthMm = 165.13,
            HeightMm = 119.0,
            Description = "Zöld színű, előnyomtatott feladóvevény. A postai ügyintéző rovatai üresen maradnak.",
            Print = new TemplatePrintSettings { MediaType = "Plain", PrePrintedPaper = true, PreferredTray = "Kézi adagoló" },
            Metadata = new TemplateMetadata
            {
                SourceUrl = PostingReceiptUrl,
                OfficialFormNumber = "3000220",
                OfficialFormVersion = "PDF: 2024-05-21 (fájlnév: 2023-v24)",
                LastVerified = VerifiedDate,
                NeedsVerification = true,
                VerificationNote = "Méret a PDF vágójeleiből (165,13 × 119,0 mm); a fizikai nyomtatvány méretét vonalzóval ellenőrizze.",
            },
        };
        t.Pages[0] = new TemplatePage
        {
            Name = "Előlap",
            Background = new BackgroundSpec { File = PostingReceiptFile, PageIndex = 0, CropX = ox, CropY = oy, SourceUrl = PostingReceiptUrl },
        };
        t.Pages.Add(new TemplatePage
        {
            Name = "Hátlap (tájékoztató)",
            IsBackSide = true,
            Background = new BackgroundSpec { File = PostingReceiptFile, PageIndex = 1, CropX = 64.77, CropY = oy, SourceUrl = PostingReceiptUrl },
        });

        var p = t.Front.Elements;
        TemplateElement Box(string name, string flag, double px, double py, double w, double h) => new()
        {
            Name = name, Type = ElementType.CheckBox, Binding = flag, X = px - ox, Y = py - oy, Width = w, Height = h,
            MarkStyle = MarkStyle.Cross, StrokeWidth = 0.35,
        };
        TemplateElement Field(string name, string binding, double px, double py, double w, double h, double font, int maxChars) => new()
        {
            Name = name, Type = ElementType.FieldText, Binding = binding, X = px - ox, Y = py - oy, Width = w, Height = h,
            FontSize = font, MinFontSize = 6.5, MaxLines = 1, Wrap = false, BaselineAtBottom = true, BottomBaselineInset = 0.9,
            MaxChars = maxChars,
        };
        p.Add(Box("Ajánlott", "service.registered", 88.13, 66.05, 4.08, 4.09));
        p.Add(Box("Tértivevény", "service.returnReceipt", 107.77, 66.03, 4.12, 4.08));
        p.Add(Box("Hivatalos irat", "service.official", 130.23, 66.06, 4.02, 4.02));
        var notice = Field("Értesítő típusa", "officialNotice", 145.28, 66.05, 10.03, 4.05, 8, 0);
        notice.Align = TextAlign.Center; notice.BottomBaselineInset = 1.0; notice.Condition = "service.official";
        p.Add(notice);
        p.Add(Box("Csomag", "service.parcel", 194.57, 66.03, 4.06, 4.06));
        p.Add(Box("SK – saját kézbe", "service.personal", 205.87, 66.03, 4.00, 4.05));
        p.Add(Box("PRI – elsőbbségi", "service.priority", 212.53, 66.07, 4.03, 4.00));
        p.Add(Box("Értéknyilvánítás", "service.insured", 207.48, 71.53, 4.00, 4.04));
        var amount = Field("Értéknyilvánítás összege", "insuredAmount", 182.5, 83.0, 34, 5, 9, 0);
        amount.Condition = "service.insured"; amount.Align = TextAlign.Right;
        p.Add(amount);
        p.Add(Field("Feladó neve", "sender.name", 90.07, 70.80, 89.55, 5.30, 10, 35));
        p.Add(Field("Feladó címe 1", "sender.addressLine1", 89.99, 76.11, 89.71, 5.76, 10, 35));
        p.Add(Field("Feladó címe 2", "sender.addressLine2", 82.91, 81.81, 96.87, 5.30, 10, 35));
        var proof = Field("Kézbesítési igazolás címzettje", "proof.recipient", 82.37, 90.89, 97.17, 4.14, 8, 50);
        proof.BottomBaselineInset = 0.7;
        p.Add(proof);
        p.Add(Field("Címzett neve", "recipient.name", 91.07, 96.04, 88.55, 5.23, 10, 40));
        p.Add(Field("Címzett címe 1", "recipient.addressLine1", 91.15, 101.51, 88.48, 5.22, 10, 40));
        p.Add(Field("Címzett címe 2", "recipient.addressLine2", 82.84, 106.71, 96.94, 5.11, 10, 40));
        return Stabilize(t);
    }

    // ---------------------------------------------------------------- CN 07

    public static DocumentTemplate Cn07()
    {
        var t = new DocumentTemplate
        {
            Id = Cn07Id,
            Name = "Nemzetközi tértivevény CN 07 (3000400)",
            Kind = DocumentKind.InternationalReturnReceipt,
            BuiltIn = true,
            WidthMm = 153.0,
            HeightMm = 105.8,
            Description = "A feladó által kitöltendő rovatok. A rendeltetési posta rovatai üresen maradnak.",
            Print = new TemplatePrintSettings { MediaType = "Plain", PrePrintedPaper = true, PreferredTray = "Kézi adagoló" },
            Metadata = new TemplateMetadata
            {
                SourceUrl = Cn07Url,
                OfficialFormNumber = "3000400",
                OfficialFormVersion = "PDF módosítva: 2021-08-24",
                LastVerified = VerifiedDate,
                NeedsVerification = true,
                VerificationNote = "Méret a PDF TrimBox-ából (153,0 × 105,8 mm); a feladatleírás 152 × 107 mm-t ad meg. Fizikai példányon ellenőrizendő.",
            },
        };
        t.Pages[0] = new TemplatePage
        {
            Name = "Előlap",
            Background = new BackgroundSpec { File = Cn07File, PageIndex = 0, CropX = 10.0, CropY = 9.583, SourceUrl = Cn07Url },
        };
        var p = t.Front.Elements;
        p.Add(new TemplateElement
        {
            Name = "Küldeményazonosító", Type = ElementType.TrackingId, Binding = "tracking.formatted",
            X = 16, Y = 15.5, Width = 60, Height = 5.5, FontSize = 10, BaselineAtBottom = true, BottomBaselineInset = 1.2, MaxLines = 1, Wrap = false,
        });
        p.Add(new TemplateElement
        {
            Name = "Küldemény címadatai", Type = ElementType.MultilineText, Binding = "recipient.lines",
            X = 16.5, Y = 25.5, Width = 59, Height = 16.3, FontSize = 8, LineSpacing = 1.1, MaxLines = 6, MinFontSize = 6,
        });
        TemplateElement Box(string n, string f, double x, double y) => new()
        {
            Name = n, Type = ElementType.CheckBox, Binding = f, X = x, Y = y, Width = 4, Height = 4, MarkStyle = MarkStyle.Cross, StrokeWidth = 0.35,
        };
        p.Add(Box("Levél", "service.letter", 15.0, 45.4));
        p.Add(Box("Elsőbbségi", "service.priority", 41.0, 45.4));
        p.Add(Box("Csomag", "service.parcel", 61.0, 45.4));
        p.Add(Box("Ajánlott", "service.registered", 15.0, 51.4));
        p.Add(Box("Értéknyilvánítás", "service.insured", 41.0, 51.4));
        string[] bindings = { "return.name", "return.city", "return.street", "return.postalCode" };
        string[] names = { "Visszaküldési név", "Visszaküldési település", "Visszaküldési utca, házszám", "Visszaküldési irányítószám" };
        double[] rows = { 50.2, 58.7, 67.2, 75.8 };
        for (var i = 0; i < 4; i++)
        {
            p.Add(new TemplateElement
            {
                Name = names[i], Type = ElementType.FieldText, Binding = bindings[i],
                X = 84, Y = rows[i] + 3.2, Width = 52.5, Height = 5.0, FontSize = 9, MinFontSize = 6.5, MaxLines = 1, Wrap = false,
                BaselineAtBottom = true, BottomBaselineInset = 0.9,
            });
        }
        return Stabilize(t);
    }

    // ---------------------------------------------------------------- Ablakos címirat

    public static DocumentTemplate WindowInsertA4()
    {
        var t = new DocumentTemplate
        {
            Id = WindowInsertId,
            Name = "Ablakos borítékhoz belső címirat (A4, harmadolva)",
            Kind = DocumentKind.WindowInsert,
            BuiltIn = true,
            WidthMm = 210,
            HeightMm = 297,
            Description = "A4-es címirat, amely harmadolva DL (vagy félbehajtva C5) ablakos borítékba kerül. " +
                          "Az ablak helyzete borítékgyártónként eltér: a címmező a sablonszerkesztőben állítható.",
            Print = new TemplatePrintSettings { MediaType = "Plain", PreferredTray = "1. tálca" },
            Metadata = new TemplateMetadata { NeedsVerification = true, VerificationNote = "Az ablak helyét a ténylegesen használt borítékon mérje meg.", LastVerified = VerifiedDate },
        };
        t.Zones.Add(Zone(ZoneKind.Window, "Borítékablak helye (állítható)", 20, 45, 90, 45));
        var p = t.Front.Elements;
        p.Add(new TemplateElement
        {
            Name = "Feladó (kis betűvel)", Type = ElementType.StaticText, Text = "{sender.name}, {sender.addressOneLine}",
            X = 25, Y = 50, Width = 80, Height = 4, FontSize = 7, MaxLines = 1, Wrap = false, MinFontSize = 6,
        });
        p.Add(new TemplateElement
        {
            Name = "Címzett", Type = ElementType.MultilineText, Binding = "recipient.lines",
            X = 25, Y = 56, Width = 80, Height = 30, FontSize = 11, LineSpacing = 1.15, MaxLines = 7, MinFontSize = 10,
        });
        p.Add(new TemplateElement
        {
            Name = "Hajtásjel 1", Type = ElementType.Line, X = 3, Y = 99, Width = 5, Height = 0, StrokeWidth = 0.2, Color = "#808080",
        });
        p.Add(new TemplateElement
        {
            Name = "Hajtásjel 2", Type = ElementType.Line, X = 3, Y = 198, Width = 5, Height = 0, StrokeWidth = 0.2, Color = "#808080",
        });
        p.Add(new TemplateElement
        {
            Name = "Iktatószám", Type = ElementType.StaticText, Text = "Iktatószám: {fileNumber}",
            X = 25, Y = 95, Width = 80, Height = 5, FontSize = 9, Condition = "fileNumber",
        });
        p.Add(new TemplateElement
        {
            Name = "Projekt", Type = ElementType.StaticText, Text = "Projekt: {project}",
            X = 105, Y = 95, Width = 80, Height = 5, FontSize = 9, Condition = "project",
        });
        return Stabilize(t);
    }

    // ---------------------------------------------------------------- Etikett

    public static DocumentTemplate AddressLabel(double w, double h, string id, string name)
    {
        var t = new DocumentTemplate
        {
            Id = id, Name = name, Kind = DocumentKind.Label, BuiltIn = true, WidthMm = w, HeightMm = h,
            Description = "Címzett-etikett A4-es etikettívhez (az ív elrendezése a tömeges nyomtatásnál állítható).",
            Print = new TemplatePrintSettings { MediaType = "Labels" },
            Metadata = new TemplateMetadata { LastVerified = VerifiedDate },
        };
        var p = t.Front.Elements;
        var font = h < 40 ? 10 : 11;
        p.Add(new TemplateElement
        {
            Name = "Feladó", Type = ElementType.StaticText, Text = "Feladó: {sender.name}, {sender.addressOneLine}",
            X = 4, Y = 3, Width = w - 8, Height = 3.5, FontSize = 6.5, MaxLines = 1, Wrap = false, MinFontSize = 5,
            Condition = "option.showSender",
        });
        p.Add(new TemplateElement
        {
            Name = "Címzett", Type = ElementType.MultilineText, Binding = "recipient.lines",
            X = 4, Y = 7.5, Width = w - 8, Height = h - 10, FontSize = font, LineSpacing = 1.1, MaxLines = 7, MinFontSize = 7,
            VAlign = VerticalAlign.Bottom,
        });
        return Stabilize(t);
    }

    // ---------------------------------------------------------------- Kalibráció

    /// <summary>
    /// Kalibrációs tesztoldal adott lapmérethez: sarokjelek, keresztek ismert helyen,
    /// mm-skálák, ismert hosszú szakaszok, adagolási nyíl.
    /// </summary>
    public static DocumentTemplate CalibrationPage(SizeMm sheet, string title = "Kalibrációs tesztoldal")
    {
        var W = sheet.Width; var H = sheet.Height;
        var t = new DocumentTemplate
        {
            Id = FormattableString.Invariant($"calibration-{W:0.#}x{H:0.#}"),
            Name = title,
            Kind = DocumentKind.CalibrationPage,
            WidthMm = W,
            HeightMm = H,
            Description = "A nyomaton mérje meg vonalzóval a referenciakeresztek távolságát a lap bal és felső élétől, valamint a 100 mm-es (vagy rövidebb) szakaszok hosszát.",
        };
        var p = t.Front.Elements;
        var info = CalibrationGeometry.For(sheet);
        const double s = 0.2;
        void L(string n, double x1, double y1, double x2, double y2, double sw = s) =>
            p.Add(new TemplateElement { Name = n, Type = ElementType.Line, X = x1, Y = y1, Width = x2 - x1, Height = y2 - y1, StrokeWidth = sw });
        void T(string text, double x, double y, double size = 7, double w = 60) =>
            p.Add(new TemplateElement { Name = "Felirat", Type = ElementType.StaticText, Text = text, X = x, Y = y, Width = w, Height = size * 0.5, FontSize = size, Wrap = false });

        // Sarokjelek a lapszéltől 'm' távolságra.
        var m = info.CornerInset;
        foreach (var (cx, cy, dx, dy) in new[] { (m, m, 1, 1), (W - m, m, -1, 1), (m, H - m, 1, -1), (W - m, H - m, -1, -1) })
        {
            L("Sarokjel", cx, cy, cx + dx * 6, cy);
            L("Sarokjel", cx, cy, cx, cy + dy * 6);
        }
        // Referenciakeresztek.
        foreach (var (cx, cy) in new[] { (info.RefA.X, info.RefA.Y), (info.RefB.X, info.RefB.Y) })
        {
            L("Kereszt", cx - 4, cy, cx + 4, cy, 0.15);
            L("Kereszt", cx, cy - 4, cx, cy + 4, 0.15);
            p.Add(new TemplateElement { Name = "Kör", Type = ElementType.Rectangle, X = cx - 1, Y = cy - 1, Width = 2, Height = 2, StrokeWidth = 0.1 });
        }
        T(FormattableString.Invariant($"A: X={info.RefA.X:0} mm, Y={info.RefA.Y:0} mm"), info.RefA.X + 5, info.RefA.Y + 2);
        T(FormattableString.Invariant($"B: X={info.RefB.X:0} mm, Y={info.RefB.Y:0} mm"), Math.Max(m, info.RefB.X - 55), info.RefB.Y - 6);

        // Vízszintes skála (mm-beosztás) és ismert szakasz.
        var hx = info.RefA.X; var hy = info.RefA.Y + 12; var hl = info.HorizontalLength;
        L("Vízszintes szakasz", hx, hy, hx + hl, hy, 0.25);
        for (var i = 0; i <= hl; i++)
        {
            var len = i % 10 == 0 ? 3.0 : i % 5 == 0 ? 2.0 : 1.0;
            L("Skála", hx + i, hy, hx + i, hy - len, 0.1);
            if (i % 10 == 0 && i > 0) T(i.ToString(System.Globalization.CultureInfo.InvariantCulture), hx + i - 1.5, hy - 6.5, 5, 8);
        }
        T(FormattableString.Invariant($"Vízszintes szakasz: {hl:0} mm"), hx, hy + 1.5, 7);

        // Függőleges skála.
        var vx = info.RefA.X; var vy = info.RefA.Y + 20; var vl = info.VerticalLength;
        L("Függőleges szakasz", vx, vy, vx, vy + vl, 0.25);
        for (var i = 0; i <= vl; i++)
        {
            var len = i % 10 == 0 ? 3.0 : i % 5 == 0 ? 2.0 : 1.0;
            L("Skála", vx, vy + i, vx + len, vy + i, 0.1);
            if (i % 10 == 0 && i > 0) T(i.ToString(System.Globalization.CultureInfo.InvariantCulture), vx + 3.5, vy + i - 1.2, 5, 8);
        }
        T(FormattableString.Invariant($"Függőleges: {vl:0} mm"), vx + 10, vy + vl - 3, 7);

        // Adagolási nyíl (felfelé = a lap teteje lép be először).
        var ax = W / 2; var ay = info.RefA.Y + 24;
        if (ay + 22 < H - m)
        {
            L("Nyíl", ax, ay + 20, ax, ay, 0.4);
            L("Nyíl", ax, ay, ax - 3, ay + 4, 0.4);
            L("Nyíl", ax, ay, ax + 3, ay + 4, 0.4);
            T("ADAGOLÁSI IRÁNY", ax + 4, ay + 6, 7, 35);
            T("(a lap ezen éle lép be először)", ax + 4, ay + 10, 6, 45);
        }
        T(title, m + 8, m + 1, 8, Math.Max(40, W - 2 * m - 20));
        T(FormattableString.Invariant($"Lapméret: {W:0.#} × {H:0.#} mm – nyomtassa 100%-os méretaránnyal"), m + 8, m + 5, 6, Math.Max(40, W - 2 * m - 20));
        return Stabilize(t);
    }

    private static PostalZone Zone(ZoneKind k, string label, double x, double y, double w, double h) =>
        new() { Kind = k, Label = label, X = x, Y = y, Width = Math.Max(0, w), Height = Math.Max(0, h) };
}

/// <summary>A kalibrációs oldal ismert geometriája (a varázsló ezekhez hasonlítja a mért értékeket).</summary>
public sealed record CalibrationGeometry(double CornerInset, PointMm RefA, PointMm RefB, double HorizontalLength, double VerticalLength)
{
    public static CalibrationGeometry For(SizeMm sheet)
    {
        var W = sheet.Width; var H = sheet.Height;
        var inset = 6.0;
        var refA = new PointMm(20, 20);
        var refB = new PointMm(W - 20, H - 20);
        var hl = Math.Floor(Math.Min(100, W - 45) / 10) * 10;
        var vl = Math.Floor(Math.Min(100, H - 50) / 10) * 10;
        return new CalibrationGeometry(inset, refA, refB, Math.Max(10, hl), Math.Max(10, vl));
    }
}
