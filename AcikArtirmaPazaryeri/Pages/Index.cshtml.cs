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

        // Bitişi en yakın 6 açık müzayede: ilki lot fişi, kalanı "Sıradakiler"
        public List<IlanKarti> Kapananlar { get; set; } = new();

        // "Sıradakiler" başlığının yanındaki satır
        public Teklif? SonTeklif { get; set; }

        // Çok teklif alan araçlar: en çok teklif alan 4 açık araç ilanı (Kapananlar'dakiler hariç)
        public List<IlanKarti> OneCikanlar { get; set; } = new();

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
                .Include(m => m.Kategori)
                .Include(m => m.MuzayedeResimleri)
                .Include(m => m.AracDetaylari)
                    .ThenInclude(a => a!.EkspertizKalemleri)
                .OrderBy(m => m.BitisZamani).ThenBy(m => m.MuzayedeId)
                .Take(6)
                .Select(m => new IlanKarti(m, m.Teklifler.Count))
                .AsSplitQuery()
                .ToListAsync();
            var kapananIdler = Kapananlar.Select(k => k.Ilan.MuzayedeId).ToList();

            SonTeklif = await _context.Teklifler
                .Include(t => t.Muzayede)
                .Where(t => t.Muzayede.Durum == MuzayedeDurumu.Aktif)
                .OrderByDescending(t => t.Zaman).ThenByDescending(t => t.TeklifId)
                .FirstOrDefaultAsync();

            // Araç ilanları, teklif sayısına göre
            var oneCikanIdler = await aciklar
                .Where(m => m.AracDetaylari != null && !kapananIdler.Contains(m.MuzayedeId))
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
        }
    }
}
