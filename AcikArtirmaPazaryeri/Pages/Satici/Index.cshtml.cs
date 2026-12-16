using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Models;
using Microsoft.EntityFrameworkCore;


namespace AcikArtirmaPazaryeri.Pages.Satici
{
    [Authorize(Roles = "Satici")]
    public class IndexModel : PageModel
    {
        private readonly AcikArtirmaPazaryeriDbContext _context;
        private readonly UserManager<Kullanici> _userManager;

        public IndexModel(AcikArtirmaPazaryeriDbContext context, UserManager<Kullanici> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        public List<Muzayede> Ilanlar { get; set; } = new();
        // 8. hafta: ilan başına teklif sayısı ve kapanan müzayedeler (sonuçlar)
        public Dictionary<int, int> TeklifSayilari { get; set; } = new();
        public List<Muzayede> Sonuclar => Ilanlar
            .Where(m => m.Durum is MuzayedeDurumu.Satildi or MuzayedeDurumu.Satilmadi)
            .OrderByDescending(m => m.BitisZamani)
            .ToList();
        public async Task OnGetAsync()
        {
            var saticiId = _userManager.GetUserId(User);
            Ilanlar = await _context.Muzayedeler
                .Where(m => m.SaticiId == saticiId)
                .Include(m => m.Kategori)
                    .ThenInclude(k => k.UstKategori) // tasarımda "Vasıta › Otomobil" gibi gösteriliyor
                .Include(m => m.OnayKayitlari) // reddedilen ilanın gerekçesi için
                .Include(m => m.Kazanan) // sonuçlar: satıcı alıcıyı tanımalı
                .OrderByDescending(m => m.OlusturmaZamani)
                .ToListAsync();
            TeklifSayilari = await _context.Teklifler
                .Where(t => t.Muzayede.SaticiId == saticiId)
                .GroupBy(t => t.MuzayedeId)
                .ToDictionaryAsync(g => g.Key, g => g.Count());
        }

        // Taslak → OnayBekliyor: ilan yöneticinin onay kuyruğuna düşer.
        public async Task<IActionResult> OnPostOnayaGonderAsync(int id)
        {
            var saticiId = _userManager.GetUserId(User);
            var muzayede = await _context.Muzayedeler.FirstOrDefaultAsync(m => m.MuzayedeId == id && m.SaticiId == saticiId);
            if (muzayede == null)
            {
                return NotFound();
            }
            // Reddedilen ilan da (ret kartındaki düğmeyle) yeniden onaya gönderilebilir.
            if (muzayede.Durum != MuzayedeDurumu.Taslak && muzayede.Durum != MuzayedeDurumu.Reddedildi)
            {
                TempData["Mesaj"] = "Sadece taslak ya da reddedilen ilanlar onaya gönderilebilir.";
                return RedirectToPage();
            }

            muzayede.Durum = MuzayedeDurumu.OnayBekliyor;
            _context.OnayKayitlari.Add(new OnayKaydi
            {
                MuzayedeId = muzayede.MuzayedeId,
                Sonuc = OnaySonucu.KuyrugaAlindi,
                Gerekce = "Satıcı ilanı onaya gönderdi.",
                OtomatikMi = false
            });
            await _context.SaveChangesAsync();

            TempData["Mesaj"] = "İlan onaya gönderildi.";
            return RedirectToPage();
        }
    }
}
