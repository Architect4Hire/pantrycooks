/** Where an article's page is read. */
export function articlePath(slug: string): string {
  return `/articles/${slug}`;
}

/** When an article went live, in words, or nothing when the server named no instant. */
export function publishedWords(publishedAt: string | null): string {
  if (!publishedAt) return '';

  const when = new Date(publishedAt);
  if (Number.isNaN(when.getTime())) return '';

  return when.toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC' });
}

/** The names under the title as one line of prose: "Ana Reyes and Sam Okafor". */
export function bylineWords(names: readonly { readonly name: string }[]): string {
  if (names.length === 0) return '';
  if (names.length === 1) return names[0].name;
  return `${names
    .slice(0, -1)
    .map((one) => one.name)
    .join(', ')} and ${names[names.length - 1].name}`;
}
