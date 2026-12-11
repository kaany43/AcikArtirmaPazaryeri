using System.ComponentModel.DataAnnotations;
using AcikArtirmaPazaryeri.Models;

namespace AcikArtirmaPazaryeri.Api
{
    // API'nin dışarıya verdiği ve dışarıdan aldığı veriler.
    // Entity'leri doğrudan döndürmüyoruz: rezerv fiyatı, satıcının e-postası gibi alanlar dışarı sızmasın
    // ve navigation property'ler sonsuz döngüye girmesin diye.

    /// <summary>Listede bir ilan.</summary>
    public record MuzayedeOzetDto(
        int MuzayedeId,
        string Baslik,
        string Kategori,
        string Sehir,
        UrunDurumu UrunDurumu,
        decimal BaslangicFiyati,
        decimal? GuncelFiyat,
        int TeklifSayisi,
        DateTime BaslangicZamani,
        DateTime BitisZamani,
        string? KapakResmi);

    /// <summary>Filtrelenmiş, sayfalı ilan listesi.</summary>
    public record SayfaliListeDto<T>(int Toplam, int Sayfa, int Boyut, List<T> Kayitlar);

    /// <summary>Tek ilanın ayrıntısı. Rezerv fiyatının kendisi gösterilmez, sadece var olup olmadığı ve karşılanıp karşılanmadığı.</summary>
    public record MuzayedeDetayDto(
        int MuzayedeId,
        string Baslik,
        string Aciklama,
        int KategoriId,
        string Kategori,
        string Satici,
        string Sehir,
        UrunDurumu UrunDurumu,
        MuzayedeDurumu Durum,
        decimal BaslangicFiyati,
        decimal MinimumArtis,
        decimal? GuncelFiyat,
        decimal EnAzTeklif,
        bool RezervVar,
        bool RezervKarsilandi,
        int TeklifSayisi,
        DateTime BaslangicZamani,
        DateTime BitisZamani,
        string? Kazanan,
        List<string> Resimler);

    /// <summary>Teklif geçmişinde bir satır. Teklif verenin adı gizlenir ("K*** Y.").</summary>
    public record TeklifDto(int TeklifId, string TeklifVeren, decimal Tutar, DateTime Zaman);

    /// <summary>POST ve PUT ile gönderilen ilan bilgileri. Zamanlar UTC (ör. 2026-12-20T18:00:00Z).</summary>
    public class MuzayedeGirdiDto : IValidatableObject
    {
        [Required(ErrorMessage = "Başlık zorunludur.")]
        [StringLength(100, ErrorMessage = "Başlık en fazla 100 karakter olabilir.")]
        public string Baslik { get; set; } = string.Empty;

        [Required(ErrorMessage = "Açıklama zorunludur.")]
        [StringLength(5000, ErrorMessage = "Açıklama en fazla 5000 karakter olabilir.")]
        public string Aciklama { get; set; } = string.Empty;

        [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir kategori girin.")]
        public int KategoriId { get; set; }

        [Range(typeof(decimal), "1", "100000000", ErrorMessage = "Başlangıç fiyatı 0'dan büyük olmalı.")]
        public decimal BaslangicFiyati { get; set; }

        [Range(typeof(decimal), "1", "100000000", ErrorMessage = "Minimum artış 0'dan büyük olmalı.")]
        public decimal MinimumArtis { get; set; }

        [Range(typeof(decimal), "1", "100000000", ErrorMessage = "Rezerv fiyatı 0'dan büyük olmalı.")]
        public decimal? RezervFiyati { get; set; }

        [Required(ErrorMessage = "Başlangıç zamanı zorunludur.")]
        public DateTime? BaslangicZamani { get; set; }

        [Required(ErrorMessage = "Bitiş zamanı zorunludur.")]
        public DateTime? BitisZamani { get; set; }

        [Required(ErrorMessage = "Şehir zorunludur.")]
        [StringLength(50, ErrorMessage = "Şehir en fazla 50 karakter olabilir.")]
        public string Sehir { get; set; } = string.Empty;

        [EnumDataType(typeof(UrunDurumu), ErrorMessage = "Ürün durumu Sıfır, AzKullanilmis ya da IkinciEl olmalı.")]
        public UrunDurumu UrunDurumu { get; set; } = UrunDurumu.IkinciEl;

        // Satici/Ekle formundaki kurallarla aynı.
        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (BaslangicZamani == null || BitisZamani == null)
            {
                yield break;
            }
            if (BitisZamani.Value.ToUniversalTime() <= BaslangicZamani.Value.ToUniversalTime())
            {
                yield return new ValidationResult("Bitiş, başlangıçtan sonra olmalı.", new[] { nameof(BitisZamani) });
            }
            if (BaslangicZamani.Value.ToUniversalTime() < DateTime.UtcNow.AddMinutes(-5))
            {
                yield return new ValidationResult("Başlangıç geçmişte olamaz.", new[] { nameof(BaslangicZamani) });
            }
            if (RezervFiyati.HasValue && RezervFiyati < BaslangicFiyati)
            {
                yield return new ValidationResult("Rezerv fiyatı başlangıç fiyatından küçük olamaz.", new[] { nameof(RezervFiyati) });
            }
        }
    }
}
