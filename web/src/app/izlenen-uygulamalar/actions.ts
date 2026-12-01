"use server";

import { revalidatePath } from "next/cache";
import { addMonitoredApp, removeMonitoredApp, updateMonitoredApp, type FieldErrors } from "@/lib/api-client";

const PAGE = "/izlenen-uygulamalar";

export type AppFormState = { errors?: FieldErrors; message?: string; saved?: string };

export type EklemeState = {
  /** Her gönderimde artar: alanlar ve mesaj sonuca göre yeniden kurulur (plan 0015 risk 2; 0015 review F-3). */
  deneme: number;
  saved?: string;
  errors?: FieldErrors;
  message?: string;
  /** Reddedilen kayıtta girilen değerler alanlara geri gelir (Spec 0016, CB-4). */
  values?: { serviceName: string; healthUrl: string };
};

/**
 * Panelde tek ekleme yolu: bu ekrandaki + düğmesiyle açılan pencere (Spec 0016, CB-3, CB-4). Kurallar backend'dedir
 * (0005 R-1–R-3, AC-11): alan hataları alan adlarıyla, aynı ServiceName ServiceName alanına, 200 sınırı genel mesaj
 * olarak gelir. Başarıda ekran yeniden doğrulanır; liste yeni veriyi sayfa yenilenmeden gösterir.
 */
export async function uygulamaEkleAction(previous: EklemeState, form: FormData): Promise<EklemeState> {
  const values = {
    serviceName: String(form.get("serviceName") ?? ""),
    healthUrl: String(form.get("healthUrl") ?? ""),
  };
  const deneme = previous.deneme + 1;
  const result = await addMonitoredApp(values, PAGE);
  if (result.ok) {
    revalidatePath(PAGE);
    return { deneme, saved: values.serviceName.trim() };
  }
  if (result.kind === "validation") {
    return { deneme, values, errors: result.errors };
  }
  if (result.kind === "conflict") {
    return { deneme, values, message: result.message };
  }
  return { deneme, values, message: "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin." };
}

/** Sağlık adresinin değişimi (Spec 0005, AC-9): adres değiştiyse durum Bilinmiyor'a döner; aynı adres değişiklik sayılmaz. */
export async function uygulamaDuzenleAction(_previous: AppFormState, form: FormData): Promise<AppFormState> {
  const id = String(form.get("id") ?? "");
  const result = await updateMonitoredApp(id, String(form.get("healthUrl") ?? ""), PAGE);
  if (result.ok) {
    revalidatePath(PAGE);
    return { saved: id };
  }
  return failure(result);
}

export type RemoveState = { message?: string };

/** İzlemeden çıkarma (Spec 0005, AC-9). Zaten çıkarılmışsa liste yenilenir. */
export async function uygulamaCikarAction(_previous: RemoveState, form: FormData): Promise<RemoveState> {
  const result = await removeMonitoredApp(String(form.get("id") ?? ""), PAGE);
  if (result.ok || result.kind === "notFound") {
    revalidatePath(PAGE);
    return {};
  }
  return { message: "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin." };
}

function failure(result: { kind: string; errors?: FieldErrors; message?: string }): AppFormState {
  if (result.kind === "validation") {
    return { errors: result.errors };
  }
  if (result.kind === "conflict") {
    return { message: result.message };
  }
  if (result.kind === "notFound") {
    revalidatePath(PAGE);
    return { message: "Uygulama artık izlenmiyor." };
  }
  return { message: "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin." };
}
