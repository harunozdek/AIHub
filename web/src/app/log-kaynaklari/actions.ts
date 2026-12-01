"use server";

import { revalidatePath } from "next/cache";
import { addLogSource, regenerateLogSourceKey, revokeLogSourceKey, type FieldErrors, type IssuedLogSourceKey } from "@/lib/api-client";

const PAGE = "/log-kaynaklari";
const GENEL_HATA = "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin.";

export type EklemeState = {
  /** Her gönderimde artar: alan ve mesaj sonuca göre yeniden kurulur (0016 ile aynı). */
  deneme: number;
  /** Ham anahtar: yalnızca pencerenin durumunda tutulur, kalıcı bir yere yazılmaz (plan 0017 risk 4). */
  issued?: IssuedLogSourceKey;
  errors?: FieldErrors;
  message?: string;
  /** Reddedilen kayıtta girilen değer alana geri gelir (AC-3). */
  value?: string;
};

/**
 * Log kaynağı ekleme (Spec 0017, AC-2, AC-3). Kurallar backend'dedir: boş, uzun, AIHub'ın kendi adı ve zaten kaynak olan
 * ServiceName `serviceName` alan hatası olarak gelir. Başarıda anahtar bir kez döner ve liste yeniden doğrulanır.
 */
export async function kaynakEkleAction(previous: EklemeState, form: FormData): Promise<EklemeState> {
  const value = String(form.get("serviceName") ?? "");
  const deneme = previous.deneme + 1;
  const result = await addLogSource(value, PAGE);
  if (result.ok) {
    revalidatePath(PAGE);
    return { deneme, issued: result.data };
  }
  if (result.kind === "validation") {
    return { deneme, value, errors: result.errors };
  }
  return { deneme, value, message: GENEL_HATA };
}

export type AnahtarIslemi = "yenile" | "iptal";

export type OnayState = {
  deneme: number;
  /** Yenilemede yeni anahtar (bir kez). */
  issued?: IssuedLogSourceKey;
  /** İptal tamamlandı. */
  revoked?: boolean;
  message?: string;
};

/**
 * Onaylanmış anahtar işlemi (Spec 0017, R-4, AC-5, AC-6). Hata durumunda anahtar değişmez, pencere açık kalır. Kaynak
 * artık yoksa liste yenilenir.
 */
export async function anahtarIslemiAction(previous: OnayState, form: FormData): Promise<OnayState> {
  const id = String(form.get("id") ?? "");
  const islem = String(form.get("islem") ?? "") as AnahtarIslemi;
  const deneme = previous.deneme + 1;
  if (islem === "yenile") {
    const result = await regenerateLogSourceKey(id, PAGE);
    if (result.ok) {
      revalidatePath(PAGE);
      return { deneme, issued: result.data };
    }
    return hata(deneme, result.kind);
  }
  const result = await revokeLogSourceKey(id, PAGE);
  if (result.ok) {
    revalidatePath(PAGE);
    return { deneme, revoked: true };
  }
  return hata(deneme, result.kind);
}

function hata(deneme: number, kind: string): OnayState {
  if (kind === "notFound") {
    revalidatePath(PAGE);
    return { deneme, message: "Log kaynağı bulunamadı." };
  }
  return { deneme, message: GENEL_HATA };
}
