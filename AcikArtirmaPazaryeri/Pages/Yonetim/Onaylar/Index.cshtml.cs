using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Models;
using AcikArtirmaPazaryeri.Servisler;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AcikArtirmaPazaryeri.Pages.Yonetim.Onaylar
{
    [Authorize(Roles = "Yonetici")]
    public class IndexModel : PageModel
    {
        private readonly AcikArtirmaPazaryeriDbContext _context;
        private readonly UserManager<Kullanici> _userManager;
        private readonly OnayServisi _onayServisi;

        public IndexModel(AcikArtirmaPazaryeriDbContext context, UserManager<Kullanici> userManager, OnayServisi onayServisi)
        {
            _context = context;
            _userManager = userManager;
            _onayServisi = onayServisi;
        }

        // Onay masası bir seferde tek ilan gösterir; sıradaki ilanlar sadece lot no olarak görünür.
        public List<int> Sira { get; set; } = new();
        public Muzayede? Ilan { get; set; }
        public DateTime? GonderilmeZamani { get; set; }
        public int? SonrakiId { get; set; }
        public List<KontrolSonucu> Kontroller { get; set; } = new();
        public int BugunOnay { get; set; }
        public int BugunRet { get; set; }
        public List<OnayKaydi> SonKararlar { get; set; } = new();

        public async Task OnGetAsync(int? id)
        {
            // İlk gelen ilk onaylanır
            Sira = await BekleyenIdleriAsync();

            var gosterilecek = id != null && Sira.Contains(id.Value) ? id.Value : Sira.FirstOrDefault();
            if (gosterilecek != 0)
            {
                Ilan = await _onayServisi.IlanSorgusu().FirstAsync(m => m.MuzayedeId == gosterilecek);

                GonderilmeZamani = await _context.OnayKayitlari
                    .Where(o => o.MuzayedeId == gosterilecek && o.Sonuc == OnaySonucu.KuyrugaAlindi)
                    .OrderByDescending(o => o.Tarih)
                    .Select(o => (DateTime?)o.Tarih)
                    .FirstOrDefaultAsync() ?? Ilan.OlusturmaZamani;

                // "Atla": sıradaki ilan, sondaysa başa döner
                var sira = Sira.IndexOf(gosterilecek);
                SonrakiId = Sira.Count > 1 ? Sira[(sira + 1) % Sira.Count] : null;

                Kontroller = await _onayServisi.KontrolEtAsync(Ilan);
            }

            var bugun = DateTime.Today.ToUniversalTime();
            BugunOnay = await _context.OnayKayitlari.CountAsync(o => o.Tarih >= bugun && o.Sonuc == OnaySonucu.Onaylandi);
            BugunRet = await _context.OnayKayitlari.CountAsync(o => o.Tarih >= bugun && o.Sonuc == OnaySonucu.Reddedildi);

            // Satıcının "onaya gönderdi" kayıtları hariç son 5 karar
            SonKararlar = await _context.OnayKayitlari
                .Where(o => o.Sonuc != OnaySonucu.KuyrugaAlindi)
                .Include(o => o.Muzayede)
                .Include(o => o.Yonetici)
                .OrderByDescending(o => o.Tarih)
                .Take(5)
                .ToListAsync();
        }

        private Task<List<int>> BekleyenIdleriAsync() => _context.Muzayedeler
            .Where(m => m.Durum == MuzayedeDurumu.OnayBekliyor)
            .OrderBy(m => m.OlusturmaZamani)
            .Select(m => m.MuzayedeId)
            .ToListAsync();

        // İşlemden sonra sıradaki bekleyen ilana geçilir (yoksa boş masa).
        private async Task<IActionResult> SonrakineGitAsync()
        {
            var sonraki = (await BekleyenIdleriAsync()).FirstOrDefault();
            return sonraki == 0 ? RedirectToPage() : RedirectToPage(new { id = sonraki });
        }

        // OnayBekliyor → Aktif
        public async Task<IActionResult> OnPostOnaylaAsync(int id)
        {
            var muzayede = await _context.Muzayedeler.FindAsync(id);
            if (muzayede == null)
            {
                return NotFound();
            }
            if (muzayede.Durum != MuzayedeDurumu.OnayBekliyor)
            {
                TempData["Mesaj"] = "Bu ilan onay beklemiyor.";
                return RedirectToPage();
            }

            muzayede.Durum = MuzayedeDurumu.Aktif;
            _context.OnayKayitlari.Add(new OnayKaydi
            {
                MuzayedeId = muzayede.MuzayedeId,
                Sonuc = OnaySonucu.Onaylandi,
                OtomatikMi = false,
                YoneticiId = _userManager.GetUserId(User)
            });
            await _context.SaveChangesAsync();

            TempData["Mesaj"] = $"\"{muzayede.Baslik}\" onaylandı ve yayına alındı.";
            return await SonrakineGitAsync();
        }

        // OnayBekliyor → Reddedildi (gerekçe zorunlu)
        public async Task<IActionResult> OnPostReddetAsync(int id, string? gerekce)
        {
            var muzayede = await _context.Muzayedeler.FindAsync(id);
            if (muzayede == null)
            {
                return NotFound();
            }
            if (muzayede.Durum != MuzayedeDurumu.OnayBekliyor)
            {
                TempData["Mesaj"] = "Bu ilan onay beklemiyor.";
                return RedirectToPage();
            }
            gerekce = gerekce?.Trim();
            if (string.IsNullOrEmpty(gerekce))
            {
                TempData["Mesaj"] = "Reddetmek için bir gerekçe seç ya da yaz.";
                return RedirectToPage(new { id });
            }
            if (gerekce.Length > 500)
            {
                gerekce = gerekce.Substring(0, 500);
            }

            muzayede.Durum = MuzayedeDurumu.Reddedildi;
            _context.OnayKayitlari.Add(new OnayKaydi
            {
                MuzayedeId = muzayede.MuzayedeId,
                Sonuc = OnaySonucu.Reddedildi,
                Gerekce = gerekce,
                OtomatikMi = false,
                YoneticiId = _userManager.GetUserId(User)
            });
            await _context.SaveChangesAsync();

            TempData["Mesaj"] = $"\"{muzayede.Baslik}\" reddedildi.";
            return await SonrakineGitAsync();
        }
    }
}
