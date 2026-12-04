using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using PostaPrint.Core.Model;

namespace PostaPrint.App.ViewModels;

public sealed record Choice<T>(T Value, string Text)
{
    public override string ToString() => Text;
}

/// <summary>
/// Az „Új küldemény” űrlap nézetmodellje. A mezők a <see cref="Shipment"/> modellbe íródnak; minden
/// módosítás <see cref="Changed"/> eseményt vált ki (az előnézet késleltetve frissül).
/// </summary>
public sealed class ShipmentViewModel : ObservableObject
{
    private Shipment _s = new();
    private bool _loading;

    public event EventHandler? Changed;

    public ObservableCollection<SenderProfile> Senders { get; } = new();

    public static IReadOnlyList<Choice<ShipmentKind>> Kinds { get; } = Enum.GetValues<ShipmentKind>()
        .Select(k => new Choice<ShipmentKind>(k, ShipmentNames.Display(k))).ToList();

    public static IReadOnlyList<Choice<string>> Envelopes { get; } = EnvelopeSizes.BuiltIn
        .Select(e => new Choice<string>(e.Code, $"{e.DisplayName}"))
        .Append(new Choice<string>("EGYEDI", "Egyedi méret…")).ToList();

    public static IReadOnlyList<string> StreetTypeList { get; } = StreetTypes.Common;

    public static IReadOnlyList<Choice<string>> NoticeTypes { get; } = new[]
    {
        new Choice<string>("", "–"),
        new Choice<string>("A/1", "A/1"), new Choice<string>("A/1/SK", "A/1/SK"), new Choice<string>("A/2", "A/2"),
        new Choice<string>("A/3", "A/3"), new Choice<string>("B/1", "B/1"), new Choice<string>("B/2", "B/2"),
    };

    public Shipment Shipment => _s;
    public bool IsDirty { get; set; }

    public void Load(Shipment s)
    {
        _loading = true;
        _s = s;
        _customW = _customH = "";
        if (EnvelopeSizes.Resolve(s.EnvelopeCode) is { IsCustom: true } c)
        {
            _customW = c.LongSideMm.ToString("0.#");
            _customH = c.ShortSideMm.ToString("0.#");
        }
        _selectedSender = Senders.FirstOrDefault(x => x.Id == s.SenderId);
        OnPropertyChanged(string.Empty);
        _loading = false;
        IsDirty = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Touch([CallerMemberName] string? name = null)
    {
        OnPropertyChanged(name);
        if (_loading) return;
        IsDirty = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // ---------------------------------------------------------------- feladó

    private SenderProfile? _selectedSender;
    public SenderProfile? SelectedSender
    {
        get => _selectedSender;
        set
        {
            if (_selectedSender == value) return;
            _selectedSender = value;
            if (value != null)
            {
                _s.SenderId = value.Id;
                _s.Sender = value.Clone();
                if (!_loading && string.IsNullOrWhiteSpace(_s.ProofEmail)) ProofEmail = value.ProofEmail;
            }
            Touch();
            OnPropertyChanged(nameof(SenderSummary));
        }
    }

    public string SenderSummary
    {
        get
        {
            if (_selectedSender == null) return "Nincs feladó kiválasztva.";
            var lines = AddressFormatter.SenderLines(_s.Sender);
            return _s.Sender.MailingAddress.IsEmpty
                ? "A profilban nincs levelezési cím – a Feladók oldalon töltse ki."
                : string.Join(", ", lines.Skip(1));
        }
    }

    // ---------------------------------------------------------------- címzett

    private PostalAddress A => _s.Recipient.Address;

    public long? RecipientId { get => _s.Recipient.RecipientId; set { _s.Recipient.RecipientId = value; Touch(); } }
    public string RecipientName { get => _s.Recipient.Name; set { _s.Recipient.Name = value; Touch(); } }
    public string RecipientDepartment { get => _s.Recipient.Department; set { _s.Recipient.Department = value; Touch(); } }
    public string RecipientContact { get => _s.Recipient.ContactName; set { _s.Recipient.ContactName = value; Touch(); } }
    public string PostalCode { get => A.PostalCode; set { A.PostalCode = value.Trim(); Touch(); } }
    public string City { get => A.City; set { A.City = value; Touch(); } }
    public string District { get => A.District; set { A.District = value; Touch(); } }
    public string StreetName { get => A.StreetName; set { A.StreetName = value; Touch(); } }
    public string StreetType { get => A.StreetType; set { A.StreetType = value; Touch(); } }
    public string HouseNumber { get => A.HouseNumber; set { A.HouseNumber = value; Touch(); } }
    public string BuildingDetail { get => A.BuildingDetail; set { A.BuildingDetail = value; Touch(); } }
    public string ParcelNumber { get => A.ParcelNumber; set { A.ParcelNumber = value; Touch(); } }
    public string PoBox { get => A.PoBox; set { A.PoBox = value; Touch(); } }
    public string Country
    {
        get => A.Country;
        set { A.Country = value; Touch(); OnPropertyChanged(nameof(IsForeign)); }
    }
    public string ForeignStreetLine { get => A.ForeignStreetLine; set { A.ForeignStreetLine = value; Touch(); } }
    public bool IsForeign => !A.IsDomestic;

    public void SetRecipient(Recipient r, PostalAddress? address = null)
    {
        _loading = true;
        _s.Recipient = new RecipientSnapshot
        {
            RecipientId = r.Id,
            Name = r.Name,
            Department = r.Department,
            ContactName = r.ContactName,
            Address = (address ?? r.PrimaryAddress).Clone(),
        };
        OnPropertyChanged(string.Empty);
        _loading = false;
        IsDirty = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetParsed(ParsedAddress p)
    {
        _loading = true;
        _s.Recipient = new RecipientSnapshot { Name = p.Name, Department = p.Department, ContactName = p.ContactName, Address = p.Address.Clone() };
        OnPropertyChanged(string.Empty);
        _loading = false;
        IsDirty = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // ---------------------------------------------------------------- küldemény

    public ShipmentKind Kind
    {
        get => _s.Kind;
        set
        {
            if (_s.Kind == value) return;
            var extras = _s.Services & (PostalServices.Priority | PostalServices.PersonalDelivery | PostalServices.InsuredValue | PostalServices.ElectronicProof);
            _s.Kind = value;
            _s.Services = ServiceRules.ServicesFor(value, extras);
            Touch();
            OnPropertyChanged(nameof(ServicesText));
            OnPropertyChanged(nameof(IsOfficial));
            OnPropertyChanged(nameof(IsBooked));
            OnPropertyChanged(nameof(HasReturnReceipt));
            foreach (var n in new[] { nameof(Priority), nameof(PersonalDelivery), nameof(InsuredValue), nameof(ElectronicProof) }) OnPropertyChanged(n);
        }
    }

    private bool Has(PostalServices f) => _s.Services.HasFlag(f);
    private void SetFlag(PostalServices f, bool on, [CallerMemberName] string? name = null)
    {
        var extras = (_s.Services & ~f) | (on ? f : PostalServices.None);
        _s.Services = ServiceRules.ServicesFor(_s.Kind, extras);
        Touch(name);
        OnPropertyChanged(nameof(ServicesText));
    }

    public bool Priority { get => Has(PostalServices.Priority); set => SetFlag(PostalServices.Priority, value); }
    public bool PersonalDelivery { get => Has(PostalServices.PersonalDelivery); set => SetFlag(PostalServices.PersonalDelivery, value); }
    public bool InsuredValue { get => Has(PostalServices.InsuredValue); set => SetFlag(PostalServices.InsuredValue, value); }
    public bool ElectronicProof { get => Has(PostalServices.ElectronicProof); set => SetFlag(PostalServices.ElectronicProof, value); }
    public bool IsOfficial => _s.Kind == ShipmentKind.OfficialDocument;
    public bool IsBooked => ServiceRules.IsBooked(_s.Kind);
    public bool HasReturnReceipt => Has(PostalServices.ReturnReceipt);
    public string ServicesText => "Szolgáltatások: " + ShipmentNames.Display(_s.Services);

    public string InsuredAmount
    {
        get => _s.InsuredAmount?.ToString("0") ?? "";
        set { _s.InsuredAmount = decimal.TryParse(value.Replace(" ", ""), out var d) ? d : null; Touch(); }
    }

    public string WeightGrams
    {
        get => _s.WeightGrams?.ToString() ?? "";
        set { _s.WeightGrams = int.TryParse(value.Trim(), out var g) && g > 0 ? g : null; Touch(); }
    }

    public string ProofEmail { get => _s.ProofEmail; set { _s.ProofEmail = value.Trim(); Touch(); } }
    public bool FillProofRecipientField { get => _s.FillProofRecipientField; set { _s.FillProofRecipientField = value; Touch(); } }
    public string OfficialNoticeType { get => _s.OfficialNoticeType; set { _s.OfficialNoticeType = value; Touch(); } }

    // ---------------------------------------------------------------- boríték

    private string _customW = "", _customH = "";

    public string EnvelopeChoice
    {
        get => EnvelopeSizes.Resolve(_s.EnvelopeCode) is { IsCustom: true } ? "EGYEDI" : _s.EnvelopeCode;
        set
        {
            if (value == "EGYEDI")
            {
                if (_customW.Length == 0) { _customW = "220"; _customH = "110"; }
                ApplyCustom();
            }
            else _s.EnvelopeCode = value;
            Touch();
            OnPropertyChanged(nameof(IsCustomEnvelope));
            OnPropertyChanged(nameof(CustomWidth));
            OnPropertyChanged(nameof(CustomHeight));
            OnPropertyChanged(nameof(EnvelopeWarning));
        }
    }

    public bool IsCustomEnvelope => EnvelopeChoice == "EGYEDI";
    public string CustomWidth { get => _customW; set { _customW = value; ApplyCustom(); Touch(); } }
    public string CustomHeight { get => _customH; set { _customH = value; ApplyCustom(); Touch(); } }

    private void ApplyCustom()
    {
        if (double.TryParse(_customW.Replace('.', ','), out var w) && double.TryParse(_customH.Replace('.', ','), out var h) && w > 20 && h > 20)
            _s.EnvelopeCode = EnvelopeSizes.Custom(w, h).Code;
        OnPropertyChanged(nameof(EnvelopeWarning));
    }

    public string EnvelopeWarning
    {
        get
        {
            var e = EnvelopeSizes.Resolve(_s.EnvelopeCode);
            if (e == null) return "Érvénytelen borítékméret.";
            return string.Join("\n", EnvelopeSizes.CheckPostalLimits(e).Select(i => i.Message));
        }
    }

    public bool WindowEnvelope { get => _s.EnvelopeOptions.Window; set { _s.EnvelopeOptions.Window = value; Touch(); } }
    public bool ShowSenderOnEnvelope { get => _s.EnvelopeOptions.ShowSender; set { _s.EnvelopeOptions.ShowSender = value; Touch(); } }
    public bool ShowRecipientOnEnvelope { get => _s.EnvelopeOptions.ShowRecipient; set { _s.EnvelopeOptions.ShowRecipient = value; Touch(); } }
    public bool ShowLogo { get => _s.EnvelopeOptions.ShowLogo; set { _s.EnvelopeOptions.ShowLogo = value; Touch(); } }
    public bool ShowPostalMarks { get => _s.EnvelopeOptions.ShowPostalMarks; set { _s.EnvelopeOptions.ShowPostalMarks = value; Touch(); } }

    // ---------------------------------------------------------------- azonosító, egyéb

    public string TrackingNumber
    {
        get => _s.TrackingNumber;
        set
        {
            _s.TrackingNumber = TrackingNumbers.Normalize(value);
            Touch();
            OnPropertyChanged(nameof(TrackingInfo));
        }
    }

    public string TrackingInfo
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_s.TrackingNumber)) return "Az azonosítót a Posta adja (ePostakönyv / előre kiadott azonosítók). A program nem generál azonosítót.";
            var a = TrackingNumbers.Analyze(_s.TrackingNumber);
            return a.Message;
        }
    }

    public string FileNumber { get => _s.FileNumber; set { _s.FileNumber = value; Touch(); } }
    public string ProjectName { get => _s.ProjectName; set { _s.ProjectName = value; Touch(); } }
    public string InternalReference { get => _s.InternalReference; set { _s.InternalReference = value; Touch(); } }
    public string Note { get => _s.Note; set { _s.Note = value; Touch(); } }

    public string HeaderText => _s.Id == 0 ? "Új küldemény" : $"Küldemény {_s.InternalId} – {ShipmentNames.Display(_s.Status)}";

    public void RefreshHeader() => OnPropertyChanged(nameof(HeaderText));
}
