using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace AcikArtirmaPazaryeri.Pages.Muzayedeler
{
    public class IndexModel : PageModel
    {
        private readonly AcikArtirmaPazaryeriDbContext _context;

        public IndexModel(AcikArtirmaPazaryeriDbContext context)
        {
            _context = context;
        }

        public const int SayfaBoyutu = 12;

        // Filtreler adres çubuğundan (?KategoriId=3&Sayfa=2) gelir.
        [BindProperty(SupportsGet = true)] public string? Arama { get; set; }
        [BindProperty(SupportsGet = true)] public int? KategoriId { get; set; }
        [BindProperty(SupportsGet = true)] public int? MinFiyat { get; set; }
        [BindProperty(SupportsGet = true)] public int? MaxFiyat { get; set; }
        [BindProperty(SupportsGet = true)] public string? Sehir { get; set; }
        [BindProperty(SupportsGet = true)] public UrunDurumu? UrunDurumu { get; set; }

        // Araç filtreleri
        [BindProperty(SupportsGet = true)] public int? MarkaId { get; set; }
        [BindProperty(SupportsGet = true)] public int? AracModeliId { get; set; }
        [BindProperty(SupportsGet = true)] public int? MinYil { get; set; }
        [BindProperty(SupportsGet = true)] public int? MaxYil { get; set; }
        [BindProperty(SupportsGet = true)] public int? MinKm { get; set; }
        [BindProperty(SupportsGet = true)] public int? MaxKm { get; set; }
        [BindProperty(SupportsGet = true)] public YakitTuru? YakitTuru { get; set; }
        [BindProperty(SupportsGet = true)] public VitesTuru? VitesTuru { get; set; }

        [BindProperty(SupportsGet = true)] public int Sayfa { get; set; } = 1;

        // Görünüm: "katalog" ya da boş (kart). Sıralama: bitis (varsayılan), yeni, artan, azalan.
        [BindProperty(SupportsGet = true)] public string? Gorunum { get; set; }
        [BindProperty(SupportsGet = true)] public string? Siralama { get; set; }
        public bool KatalogMu => Gorunum == "katalog";

        public List<IlanKarti> Ilanlar { get; set; } = new();
        public int ToplamIlan { get; set; }
        public int ToplamSayfa { get; set; }
        public Kategori? SeciliKategori { get; set; }
        public bool AracFiltreleriAcik { get; set; }
        public int AcikMuzayedeSayisi { get; set; }

        // Fiyat histogramı: fiyat filtresi hariç diğer filtrelere uyan ilanların 24 eşit aralıktaki sayıları.
        public const int HistogramAraligi = 24;
        public List<int> FiyatDagilimi { get; set; } = new();
        public decimal HistogramUst { get; set; }

        public List<SelectListItem> Kategoriler { get; set; } = new();
        public List<SelectListItem> Sehirler { get; set; } = new();
        public List<SelectListItem> Markalar { get; set; } = new();
        public List<SelectListItem> Modeller { get; set; } = new();

        public async Task OnGetAsync()
        {
            // Ziyaretçiler sadece yayındaki (Aktif) ilanları görür.
            var sorgu = _context.Muzayedeler
                .Where(m => m.Durum == MuzayedeDurumu.Aktif);

            if (KategoriId != null)
            {
                SeciliKategori = await _context.Kategoriler.FindAsync(KategoriId);
                // Ana kategori seçilince alt kategorilerin ilanları da gelir.
                sorgu = sorgu.Where(m => m.KategoriId == KategoriId || m.Kategori.UstKategoriId == KategoriId);
            }
            AracFiltreleriAcik = SeciliKategori?.AracKategorisiMi == true;

            if (!string.IsNullOrWhiteSpace(Arama))
            {
                var metin = Arama.Trim();
                var aranan = $"%{metin}%";
                // "42" ya da "LOT 0042" yazılırsa ilan numarası da aranır.
                var lotMetni = metin.StartsWith("lot", StringComparison.OrdinalIgnoreCase) ? metin[3..].Trim() : metin;
                if (int.TryParse(lotMetni, out var lotNo))
                {
                    sorgu = sorgu.Where(m => m.MuzayedeId == lotNo || EF.Functions.ILike(m.Baslik, aranan) || EF.Functions.ILike(m.Aciklama, aranan));
                }
                else
                {
                    sorgu = sorgu.Where(m => EF.Functions.ILike(m.Baslik, aranan) || EF.Functions.ILike(m.Aciklama, aranan));
                }
            }
            if (!string.IsNullOrWhiteSpace(Sehir))
            {
                sorgu = sorgu.Where(m => m.Sehir == Sehir);
            }
            if (UrunDurumu != null)
            {
                sorgu = sorgu.Where(m => m.UrunDurumu == UrunDurumu);
            }

            if (AracFiltreleriAcik)
            {
                if (MarkaId != null)
                {
                    sorgu = sorgu.Where(m => m.AracDetaylari!.AracModeli.MarkaId == MarkaId);
                }
                if (AracModeliId != null)
                {
                    sorgu = sorgu.Where(m => m.AracDetaylari!.AracModeliId == AracModeliId);
                }
                if (MinYil != null)
                {
                    sorgu = sorgu.Where(m => m.AracDetaylari!.Yil >= MinYil);
                }
                if (MaxYil != null)
                {
                    sorgu = sorgu.Where(m => m.AracDetaylari!.Yil <= MaxYil);
                }
                if (MinKm != null)
                {
                    sorgu = sorgu.Where(m => m.AracDetaylari!.Km >= MinKm);
                }
                if (MaxKm != null)
                {
                    sorgu = sorgu.Where(m => m.AracDetaylari!.Km <= MaxKm);
                }
                if (YakitTuru != null)
                {
                    sorgu = sorgu.Where(m => m.AracDetaylari!.YakitTuru == YakitTuru);
                }
                if (VitesTuru != null)
                {
                    sorgu = sorgu.Where(m => m.AracDetaylari!.VitesTuru == VitesTuru);
                }
            }

            // Histogram fiyat filtresinden önce hesaplanır ki tüm fiyat dağılımı görünsün.
            var fiyatlar = await sorgu.Select(m => m.GuncelFiyat ?? m.BaslangicFiyati).ToListAsync();
            HistogramUst = Math.Max(100_000, Math.Ceiling((fiyatlar.Count == 0 ? 0 : fiyatlar.Max()) / 100_000m) * 100_000);
            FiyatDagilimi = new List<int>(new int[HistogramAraligi]);
            foreach (var fiyat in fiyatlar)
            {
                var aralik = (int)(fiyat / HistogramUst * HistogramAraligi);
                FiyatDagilimi[Math.Clamp(aralik, 0, HistogramAraligi - 1)]++;
            }

            // Fiyat filtresi güncel fiyata göre, teklif yoksa başlangıç fiyatına göre yapılır.
            if (MinFiyat != null)
            {
                sorgu = sorgu.Where(m => (m.GuncelFiyat ?? m.BaslangicFiyati) >= MinFiyat);
            }
            if (MaxFiyat != null)
            {
                sorgu = sorgu.Where(m => (m.GuncelFiyat ?? m.BaslangicFiyati) <= MaxFiyat);
            }

            var simdi = DateTime.UtcNow;
            AcikMuzayedeSayisi = await _context.Muzayedeler
                .CountAsync(m => m.Durum == MuzayedeDurumu.Aktif && m.BaslangicZamani <= simdi && m.BitisZamani > simdi);

            ToplamIlan = await sorgu.CountAsync();
            ToplamSayfa = Math.Max(1, (int)Math.Ceiling(ToplamIlan / (double)SayfaBoyutu));
            Sayfa = Math.Clamp(Sayfa, 1, ToplamSayfa);

            var ilanlar = await sorgu
                .Include(m => m.Kategori)
                    .ThenInclude(k => k.UstKategori)
                .Include(m => m.MuzayedeResimleri)
                .Include(m => m.AracDetaylari)
                    .ThenInclude(a => a!.AracModeli)
                        .ThenInclude(am => am.Marka)
                .Sirala(Siralama)
                .Skip((Sayfa - 1) * SayfaBoyutu)
                .Take(SayfaBoyutu)
                .ToListAsync();
            var idler = ilanlar.Select(m => m.MuzayedeId).ToList();
            var teklifSayilari = await _context.Teklifler
                .Where(t => idler.Contains(t.MuzayedeId))
                .GroupBy(t => t.MuzayedeId)
                .ToDictionaryAsync(g => g.Key, g => g.Count());
            Ilanlar = ilanlar.Select(m => new IlanKarti(m, teklifSayilari.GetValueOrDefault(m.MuzayedeId))).ToList();

            await ListeleriDoldurAsync();
        }

        private async Task ListeleriDoldurAsync()
        {
            var kategoriler = await _context.Kategoriler
                .Include(k => k.AltKategoriler)
                .Where(k => k.UstKategoriId == null)
                .OrderBy(k => k.KategoriId)
                .ToListAsync();
            foreach (var ust in kategoriler)
            {
                Kategoriler.Add(new SelectListItem(ust.KategoriAdi, ust.KategoriId.ToString()));
                foreach (var alt in ust.AltKategoriler.OrderBy(a => a.KategoriId))
                {
                    Kategoriler.Add(new SelectListItem($"{ust.KategoriAdi} › {alt.KategoriAdi}", alt.KategoriId.ToString()));
                }
            }

            Sehirler = await _context.Muzayedeler
                .Where(m => m.Durum == MuzayedeDurumu.Aktif)
                .Select(m => m.Sehir)
                .Distinct()
                .OrderBy(s => s)
                .Select(s => new SelectListItem(s, s))
                .ToListAsync();

            if (AracFiltreleriAcik)
            {
                Markalar = await _context.Markalar
                    .OrderBy(m => m.MarkaAdi)
                    .Select(m => new SelectListItem(m.MarkaAdi, m.MarkaId.ToString()))
                    .ToListAsync();
                if (MarkaId != null)
                {
                    Modeller = await _context.AracModelleri
                        .Where(m => m.MarkaId == MarkaId)
                        .OrderBy(m => m.ModelAdi)
                        .Select(m => new SelectListItem(m.ModelAdi, m.AracModeliId.ToString()))
                        .ToListAsync();
                }
            }
        }
    }

    public static class MuzayedeSiralama
    {
        // Liste sayfasındaki "Sırala" seçimi
        // Eşitlikte MuzayedeId de sıralamaya girer; yoksa aynı ilan iki sayfada çıkıp bir başkası hiç görünmeyebilir.
        public static IQueryable<Muzayede> Sirala(this IQueryable<Muzayede> sorgu, string? siralama) => siralama switch
        {
            "yeni" => sorgu.OrderByDescending(m => m.OlusturmaZamani).ThenByDescending(m => m.MuzayedeId),
            "artan" => sorgu.OrderBy(m => m.GuncelFiyat ?? m.BaslangicFiyati).ThenBy(m => m.MuzayedeId),
            "azalan" => sorgu.OrderByDescending(m => m.GuncelFiyat ?? m.BaslangicFiyati).ThenBy(m => m.MuzayedeId),
            _ => sorgu.OrderBy(m => m.BitisZamani).ThenBy(m => m.MuzayedeId) // bitişi en yakın olan önce
        };
    }
}
