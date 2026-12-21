import { ArticleBlockKind } from '../../../../models/article.models';

/** The desk's words for the server's block kinds. The values themselves are the server's. */
export const BLOCK_WORDS: Readonly<Record<ArticleBlockKind, string>> = {
  heading: 'Heading',
  paragraph: 'Paragraph',
  list: 'List',
  recipe: 'Recipe card',
  note: 'Aside',
  product: 'Product',
};

/** What each kind is for, said where one is added, so nobody has to guess which to pick. */
export const BLOCK_HINTS: Readonly<Record<ArticleBlockKind, string>> = {
  heading: 'A section heading. The page draws it under the title.',
  paragraph: 'One paragraph of prose.',
  list: 'A list, numbered or not: what you need, or what to cook.',
  recipe: 'One recipe, drawn as a card with its live title, rating and picture.',
  note: 'A short aside beside the prose — “Tip: salt it the night before.”',
  product: 'One affiliate link, drawn with its disclosure. Two in a row share one card.',
};

/** What each "Add a …" button says. Written out, so no template works an article out of an "a"/"an" rule. */
export const ADD_WORDS: Readonly<Record<ArticleBlockKind, string>> = {
  heading: 'Add a heading',
  paragraph: 'Add a paragraph',
  list: 'Add a list',
  recipe: 'Add a recipe card',
  note: 'Add an aside',
  product: 'Add a product',
};
