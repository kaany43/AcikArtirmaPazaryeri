using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Models;
using AcikArtirmaPazaryeri.Servisler;
using Microsoft.EntityFrameworkCore;


namespace AcikArtirmaPazaryeri.Pages.Satici
{
    [Authorize(Roles = "Satici")]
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

        // Taslak → Aktif (bütün kontroller geçerse) ya da OnayBekliyor (gerekçesiyle yönetici kuyruğu)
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

            try
            {
                TempData["Mesaj"] = await _onayServisi.OnayaGonderAsync(id)
                    ? "İlan kontrollerden geçti ve yayına alındı."
                    : "İlan onaya gönderildi.";
            }
            catch (DbUpdateConcurrencyException)
            {
                // Düğmeye iki kez basıldı; ilk istek ilanı zaten gönderdi.
                TempData["Mesaj"] = "İlan zaten gönderildi.";
            }
            return RedirectToPage();
        }
    }
}
