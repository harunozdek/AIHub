"use client";

import { useActionState, useEffect, useEffectEvent } from "react";
import type { IssuedLogSourceKey, LogSource } from "@/lib/api-client";
import { anahtarIslemiAction, type AnahtarIslemi, type OnayState } from "./actions";

const ikincil = "rounded border border-zinc-300 px-4 py-2 text-sm hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800";

const metinler: Record<AnahtarIslemi, { soru: (ad: string) => string; uyari: string; dugme: string }> = {
  yenile: {
    soru: (ad) => `${ad} için yeni anahtar üretilsin mi?`,
    uyari: "Mevcut anahtar hemen iptal olur. Uygulama, yeni anahtar kendisine girilene kadar log gönderemez.",
    dugme: "Anahtarı yenile",
  },
  iptal: {
    soru: (ad) => `${ad} anahtarı iptal edilsin mi?`,
    uyari: "Uygulama bu anahtarla bir daha log gönderemez. Yeni anahtarı sonradan \"Anahtarı yenile\" ile alabilirsiniz.",
    dugme: "Anahtarı iptal et",
  },
};

/** İptal edilmiş kaynakta yenileme: kesilecek bir gönderim yoktur (0017 review 1 N-1). */
const AKTIF_ANAHTAR_YOK = "Bu kaynağın aktif anahtarı yok. Yeni anahtar üretilir ve bir kez gösterilir; uygulamanıza girene kadar log gönderemez.";

/**
 * Anahtar işleminin onayı (Spec 0017, R-4, AC-5, AC-6). Onay işlemin bağlı uygulamanın log gönderimini keseceğini söyler.
 * İşlem sürerken düğmeler devre dışıdır; genel hatada pencere açık kalır ve anahtar değişmez. "Vazgeç" hiçbir şeyi
 * değiştirmez. Yenileme başarılıysa yeni anahtar üst bileşene verilir.
 */
export function OnayIcerigi({
  islem,
  kaynak,
  onAnahtar,
  onIptalEdildi,
  onVazgec,
  onIsleniyor,
}: {
  islem: AnahtarIslemi;
  kaynak: LogSource;
  onAnahtar: (issued: IssuedLogSourceKey) => void;
  onIptalEdildi: () => void;
  onVazgec: () => void;
  onIsleniyor: (isleniyor: boolean) => void;
}) {
  const [state, action, pending] = useActionState<OnayState, FormData>(async (onceki, form) => {
    const sonuc = await anahtarIslemiAction(onceki, form);
    if (sonuc.issued) onAnahtar(sonuc.issued);
    else if (sonuc.revoked) onIptalEdildi();
    return { ...sonuc, issued: undefined };
  }, { deneme: 0 });
  const durumBildir = useEffectEvent(onIsleniyor);
  const metin = metinler[islem];

  useEffect(() => {
    durumBildir(pending);
  }, [pending]);

  return (
    <form action={action} aria-label={metin.dugme} className="grid gap-4">
      <input type="hidden" name="id" value={kaynak.id} />
      <input type="hidden" name="islem" value={islem} />
      <p className="font-medium break-words">{metin.soru(kaynak.serviceName)}</p>
      <p className="text-sm text-zinc-700 dark:text-zinc-300">{islem === "yenile" && !kaynak.hasActiveKey ? AKTIF_ANAHTAR_YOK : metin.uyari}</p>
      <div aria-live="polite">
        {state.message && <p key={state.deneme} role="alert" className="text-sm text-red-700 dark:text-red-300">{state.message}</p>}
      </div>
      <div className="flex flex-wrap justify-end gap-2">
        <button id="onay-vazgec" type="button" onClick={onVazgec} disabled={pending} className={`${ikincil} disabled:opacity-60`}>Vazgeç</button>
        <button type="submit" disabled={pending} className="rounded bg-red-800 px-4 py-2 text-sm text-white hover:bg-red-900 disabled:opacity-60">
          {pending ? "İşleniyor…" : metin.dugme}
        </button>
      </div>
    </form>
  );
}
