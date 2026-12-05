// 6. hafta: SignalR ile canlı müzayede
// - Detay sayfası açıkken o müzayedenin grubuna katılır, yeni teklifi sayfa yenilenmeden gösterir.
// - Giriş yapmış kullanıcıya, teklifi geçildiğinde hangi sayfada olursa olsun bildirim çıkar.
// - Geri sayım için sunucu saatiyle tarayıcı saati arasındaki fark ölçülür (site.js: sunucuSaatFarki).
(function () {
    if (typeof signalR === 'undefined') return;

    var sayfa = document.querySelector('[data-muzayede-id]');
    var muzayedeId = sayfa ? parseInt(sayfa.getAttribute('data-muzayede-id'), 10) : null;
    var girisli = document.body.getAttribute('data-girisli') === '1';
    if (!muzayedeId && !girisli) return;

    var tl = new Intl.NumberFormat('tr-TR', { maximumFractionDigits: 0 });
    function para(tutar) { return tl.format(tutar) + ' ₺'; }
    function tarih(deger, saniyeli) {
        var secenek = { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' };
        if (saniyeli) secenek.second = '2-digit';
        return new Date(deger).toLocaleString('tr-TR', secenek).replace(',', '');
    }
    function yaz(id, metin) {
        var alan = document.getElementById(id);
        if (alan) alan.textContent = metin;
    }

    var mesajZamanlayici;
    function canliMesaj(metin) {
        var alan = document.getElementById('canli-mesaj');
        if (!alan) return;
        alan.textContent = metin;
        alan.hidden = false;
        clearTimeout(mesajZamanlayici);
        mesajZamanlayici = setTimeout(function () { alan.hidden = true; }, 8000);
    }

    var baglanti = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/muzayede')
        .withAutomaticReconnect()
        .build();

    // Aynı müzayedeyi izleyen herkese gelen yeni teklif
    baglanti.on('YeniTeklif', function (t) {
        if (t.muzayedeId !== muzayedeId) return;

        yaz('fiyat-etiket', 'Güncel teklif');
        yaz('guncel-fiyat', para(t.tutar));
        yaz('teklif-sayisi', t.teklifSayisi + ' teklif');
        yaz('en-az-not', 'En az ' + para(t.enAzTeklif));
        yaz('bitis-zamani', tarih(t.bitisZamani));

        var fiyat = document.getElementById('guncel-fiyat');
        if (fiyat) {
            fiyat.classList.remove('canli-parla');
            void fiyat.offsetWidth; // animasyonu baştan başlatmak için
            fiyat.classList.add('canli-parla');
        }

        var girdi = document.getElementById('tutar');
        if (girdi) {
            girdi.min = t.enAzTeklif;
            if (Number(girdi.value) < t.enAzTeklif) girdi.value = t.enAzTeklif;
        }

        var sayac = document.getElementById('detay-geri-sayim');
        if (sayac) {
            sayac.setAttribute('data-geri-sayim', t.bitisZamani);
            geriSayimGuncelle();
        }

        var liste = document.getElementById('teklif-gecmisi');
        if (liste) {
            liste.querySelectorAll('.teklif-en-yuksek').forEach(function (li) { li.classList.remove('teklif-en-yuksek'); });
            var li = document.createElement('li');
            li.className = 'teklif-en-yuksek canli-parla';
            [['teklif-veren', t.teklifVeren], ['teklif-zaman mono', tarih(t.zaman, true)], ['teklif-tutar', para(t.tutar)]]
                .forEach(function (h) {
                    var span = document.createElement('span');
                    span.className = h[0];
                    span.textContent = h[1];
                    li.appendChild(span);
                });
            liste.prepend(li);
            liste.hidden = false;
            var bos = document.getElementById('teklif-yok');
            if (bos) bos.remove();
        }

        canliMesaj(t.uzatildi
            ? 'Son dakikada ' + para(t.tutar) + ' teklif geldi, süre 2 dakika uzadı.'
            : 'Yeni teklif: ' + para(t.tutar));
    });

    // Sadece teklifi geçilen kullanıcıya gelir
    baglanti.on('TeklifinizGecildi', function (b) {
        var metin = '"' + b.baslik + '" için teklifiniz geçildi. Yeni teklif: ' + para(b.yeniTutar);
        if (b.muzayedeId === muzayedeId) {
            canliMesaj(metin);
        }

        var kutu = document.createElement('div');
        kutu.className = 'canli-bildirim';
        kutu.setAttribute('role', 'alert');
        var yazi = document.createElement('span');
        yazi.textContent = metin;
        kutu.appendChild(yazi);
        if (b.muzayedeId !== muzayedeId) {
            var link = document.createElement('a');
            link.href = '/Muzayedeler/Detay/' + b.muzayedeId;
            link.textContent = 'İlana git';
            kutu.appendChild(link);
        }
        var kapat = document.createElement('button');
        kapat.type = 'button';
        kapat.setAttribute('aria-label', 'Bildirimi kapat');
        kapat.textContent = '×';
        kapat.addEventListener('click', function () { kutu.remove(); });
        kutu.appendChild(kapat);
        document.body.appendChild(kutu);
        setTimeout(function () { kutu.remove(); }, 10000);
    });

    // Sunucu saatini sorar, gidiş-dönüş süresinin yarısını ağ gecikmesi sayarak farkı hesaplar.
    function saatEsitle() {
        var gonderim = Date.now();
        return baglanti.invoke('SunucuSaati').then(function (sunucu) {
            var donus = Date.now();
            sunucuSaatFarki = new Date(sunucu).getTime() - (gonderim + donus) / 2;
            geriSayimGuncelle();
        });
    }

    function hazirla() {
        var isler = [saatEsitle()];
        if (muzayedeId) isler.push(baglanti.invoke('MuzayedeyeKatil', muzayedeId));
        return Promise.all(isler);
    }

    baglanti.onreconnected(hazirla);
    baglanti.start().then(hazirla).catch(function (hata) { console.error('SignalR bağlantısı kurulamadı', hata); });
})();
