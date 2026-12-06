using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AcikArtirmaPazaryeri.Pages
{
    public class IndexModel : PageModel
    {
        private readonly AcikArtirmaPazaryeriDbContext _context;

        // DI, Program.cs'de kaydettigimiz DbContext'i buraya veriyor
        public IndexModel(AcikArtirmaPazaryeriDbContext context)
        {
            _context = context;
        }

        public List<Kategori> UstKategoriler { get; set; } = new();

        // Kapanış tahtası: bitişi en yakın 6 açık müzayede
        public List<Muzayede> Kapananlar { get; set; } = new();

        // Öne çıkan vasıtalar: en çok teklif alan 4 açık araç ilanı
        public List<IlanKarti> OneCikanlar { get; set; } = new();

        // Ana kategori id -> o kategori ve alt kategorilerindeki açık ilan sayısı
        public Dictionary<int, int> AcikSayilari { get; set; } = new();

        public async Task OnGetAsync()
        {
            var simdi = DateTime.UtcNow;
            var aciklar = _context.Muzayedeler
                .Where(m => m.Durum == MuzayedeDurumu.Aktif && m.BaslangicZamani <= simdi && m.BitisZamani > simdi);

            UstKategoriler = await _context.Kategoriler
                .Where(k => k.UstKategoriId == null)   // sadece ana kategoriler
                .Include(k => k.AltKategoriler)        // alt kategorileri de yukle
                .OrderBy(k => k.KategoriId)
                .ToListAsync();

            Kapananlar = await aciklar
                .OrderBy(m => m.BitisZamani)
                .Take(6)
                .ToListAsync();

            // Araç ilanları, teklif sayısına göre
            var oneCikanIdler = await aciklar
                .Where(m => m.AracDetaylari != null)
                .Select(m => new { m.MuzayedeId, Sayi = _context.Teklifler.Count(t => t.MuzayedeId == m.MuzayedeId) })
                .OrderByDescending(x => x.Sayi).ThenBy(x => x.MuzayedeId)
                .Take(4)
                .ToListAsync();
            var idler = oneCikanIdler.Select(x => x.MuzayedeId).ToList();
            var ilanlar = await _context.Muzayedeler
                .Where(m => idler.Contains(m.MuzayedeId))
                .Include(m => m.Kategori)
                .Include(m => m.MuzayedeResimleri)
                .Include(m => m.AracDetaylari)
                    .ThenInclude(a => a!.AracModeli)
                        .ThenInclude(am => am.Marka)
                .ToListAsync();
            OneCikanlar = oneCikanIdler
                .Select(x => new IlanKarti(ilanlar.First(m => m.MuzayedeId == x.MuzayedeId), x.Sayi))
                .ToList();

            // İlanlar alt kategoride durur; sayıyı üst kategoriye topla
            var kategoriSayilari = await aciklar
                .GroupBy(m => new { m.KategoriId, m.Kategori.UstKategoriId })
                .Select(g => new { g.Key.KategoriId, g.Key.UstKategoriId, Sayi = g.Count() })
                .ToListAsync();
            AcikSayilari = kategoriSayilari
                .GroupBy(x => x.UstKategoriId ?? x.KategoriId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Sayi));
        }
    }
}
