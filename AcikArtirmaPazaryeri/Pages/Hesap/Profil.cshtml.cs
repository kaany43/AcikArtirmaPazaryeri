using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Authorization;
using System.ComponentModel.DataAnnotations;
using AcikArtirmaPazaryeri.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using AcikArtirmaPazaryeri.Data;

namespace AcikArtirmaPazaryeri.Pages.Hesap
{
    // Profil sayfasındaki "Tekliflerim" sekmesinin bir satırı: ilan + benim o ilana verdiğim en yüksek teklif.
    public record TeklifimSatiri(Muzayede Ilan, decimal BenimEnYuksek, int TeklifSayim);

    [Authorize]
    public class ProfilModel : PageModel
    {
        private readonly UserManager<Kullanici> _userManager;
        private readonly SignInManager<Kullanici> _signInManager;
        private readonly AcikArtirmaPazaryeriDbContext _context;
        public ProfilModel(UserManager<Kullanici> userManager, SignInManager<Kullanici> signInManager, AcikArtirmaPazaryeriDbContext context)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _context = context;
        }

        // 8. hafta: hareketlerim sekmeleri (?sekme=teklifler | kazandiklarim | otomatik | favoriler)
        [BindProperty(SupportsGet = true)] public string Sekme { get; set; } = "teklifler";
        public List<TeklifimSatiri> Tekliflerim { get; set; } = new();
        public List<Muzayede> Kazandiklarim { get; set; } = new();
        public List<OtomatikTeklif> OtomatikTekliflerim { get; set; } = new();
        public List<IlanKarti> Favorilerim { get; set; } = new();

        public Kullanici AktifKullanici { get; set; } = null!;
        public bool SaticiMi { get; set; } = false;
        [BindProperty] public string? FirmaAdi { get; set; }
        public async Task<IActionResult> OnGetAsync()
        {
            var kullanici = await _userManager.GetUserAsync(User);
            if (kullanici == null)
            {
                return Challenge();
            }
            AktifKullanici = kullanici;
            SaticiMi = await _userManager.IsInRoleAsync(AktifKullanici, "Satici");
            await HareketleriYukleAsync(kullanici.Id);
            return Page();
        }

        // Sekme sayıları başlıkta göründüğü için dört liste de yüklenir; hepsi kullanıcının kendi kayıtlarıyla sınırlı.
        private async Task HareketleriYukleAsync(string kullaniciId)
        {
            var ozet = await _context.Teklifler
                .Where(t => t.KullaniciId == kullaniciId)
                .GroupBy(t => t.MuzayedeId)
                .Select(g => new { MuzayedeId = g.Key, EnYuksek = g.Max(t => t.Tutar), Sayi = g.Count(), Son = g.Max(t => t.Zaman) })
                .ToListAsync();
            var idler = ozet.Select(o => o.MuzayedeId).ToList();
            var ilanlar = await _context.Muzayedeler
                .Where(m => idler.Contains(m.MuzayedeId))
                .ToDictionaryAsync(m => m.MuzayedeId);
            Tekliflerim = ozet
                .OrderByDescending(o => o.Son)
                .Select(o => new TeklifimSatiri(ilanlar[o.MuzayedeId], o.EnYuksek, o.Sayi))
                .ToList();

            Kazandiklarim = await _context.Muzayedeler
                .Where(m => m.KazananId == kullaniciId)
                .Include(m => m.Satici)
                .OrderByDescending(m => m.BitisZamani)
                .ToListAsync();

            OtomatikTekliflerim = await _context.OtomatikTeklifler
                .Where(o => o.KullaniciId == kullaniciId)
                .Include(o => o.Muzayede)
                .OrderByDescending(o => o.OlusturmaZamani)
                .ToListAsync();

            var favoriler = await _context.Favoriler
                .Where(f => f.KullaniciId == kullaniciId)
                .Include(f => f.Muzayede).ThenInclude(m => m.Kategori)
                .Include(f => f.Muzayede).ThenInclude(m => m.MuzayedeResimleri)
                .Include(f => f.Muzayede).ThenInclude(m => m.AracDetaylari)
                .OrderByDescending(f => f.EklenmeZamani)
                .ToListAsync();
            var favoriIlanlar = favoriler.Select(f => f.Muzayede).ToList();
            var favoriIdler = favoriIlanlar.Select(m => m.MuzayedeId).ToList();
            var teklifSayilari = await _context.Teklifler
                .Where(t => favoriIdler.Contains(t.MuzayedeId))
                .GroupBy(t => t.MuzayedeId)
                .ToDictionaryAsync(g => g.Key, g => g.Count());
            Favorilerim = favoriIlanlar.Select(m => new IlanKarti(m, teklifSayilari.GetValueOrDefault(m.MuzayedeId))).ToList();
        }

        public async Task<IActionResult> OnPostSaticiOlAsync()
        {
            var kullanici = await _userManager.GetUserAsync(User);
            if (kullanici == null)
            {
                return Challenge();
            }
            if (!await _userManager.IsInRoleAsync(kullanici, "Satici"))
            {
                if (!string.IsNullOrWhiteSpace(FirmaAdi))
                {
                    kullanici.FirmaAdi = FirmaAdi.Trim();
                    await _userManager.UpdateAsync(kullanici);
                }
                await _userManager.AddToRoleAsync(kullanici, "Satici");
                await _signInManager.RefreshSignInAsync(kullanici);
            }
            return RedirectToPage();
        }
    }
}
