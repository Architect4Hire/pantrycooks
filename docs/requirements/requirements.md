# PantryCooks — Product Requirements

**As of:** 2026-12-01 · **Owner:** Robert Felkins (Architect4Hire) · **Status:** approved for build, pre-MVP

This is the record the build cites. Each requirement has a stable ID (`RC-01`, `PN-03`, `NF-05` …) and a release
phase (**MVP**, **v1** or **v2**). The SCRUB prompts in
[`prompts/pantrycooks-scrub-prompts.md`](prompts/pantrycooks-scrub-prompts.md) build one requirement each, in
dependency order, and name the service that owns it. Architecture lives in [`../CLAUDE.md`](../CLAUDE.md) and
[`../.claude/rules/`](../.claude/rules/), not here.

**Changes since the first draft (2026-12-01):**

- The working name is **PantryCooks**.
- Non-functional requirements are numbered **NF-01..NF-13**.
- **AC-02 (households) moves from v1 to MVP**, because shared lists (SL-06) are MVP and need a household to share
  within.
- **PF-01** becomes a decision record first. Each Pantry product keeps its own sign-in until that record is approved
  (`.claude/rules/auth.md`).

## Overview

PantryCooks combines Allrecipes' community recipe library with Epicurious' editorial quality. It then closes the loop
from "what should I cook?" to "it's in my cart", with pantry, shopping list, grocery checkout and meal planning built
in. It is the consumer hub of the Pantry family: PantryPress supplies creator content, and CreatorPantry supplies
AI-assisted recipe development.

**Positioning.** Allrecipes wins on volume, reviews and home-cook trust. Epicurious wins on tested recipes, editorial
voice and polish. Neither runs your kitchen. PantryCooks' edge is that every recipe knows what you already own, what
you need to buy, and where it fits in your week.

### Personas

| Persona | Who they are | What they need most |
| --- | --- | --- |
| Weeknight planner | Cooks 4–5 nights a week for a household | Fast meal plans, one shopping list, less waste |
| Home-cook contributor | Shares family recipes, reviews often | Easy submission, recognition, followers |
| Food enthusiast | Wants tested, high-quality recipes and technique | Editorial content, video, premium collections |
| Budget cook | Cooks around price and what's on hand | "Cook from my pantry", cost per serving, deals |
| Dietary-constrained cook | Allergies, medical or lifestyle diets | Reliable filters, substitutions, nutrition |
| PantryPress creator | Food blogger publishing on PantryPress | Syndication, audience, attribution, revenue |

### Goals and success metrics

| Goal | Metric | Target (set before launch) |
| --- | --- | --- |
| Become the weekly cooking habit | Weekly active users; plans created per week | TBD |
| Build a deep community library | UGC recipes, reviews and photos per month | TBD |
| Turn intent into commerce | Shopping lists sent to a grocery partner; affiliate GMV | TBD |
| Grow recurring revenue | Premium conversion and churn | TBD |
| Win organic search | Indexed recipe pages; organic sessions | TBD |

## Scope and release phasing

The MVP ships a recipe site good enough to compete on its own. v1 adds the pantry-to-cart loop that sets it apart,
and v2 layers on intelligence and deeper community features. Dates are not set yet. Each phase is gated on the
previous phase's success metrics.

| Phase | Theme | Headline features |
| --- | --- | --- |
| **MVP** | A recipe site people trust | Structured recipes and search; ratings, reviews and made-its; recipe box and profiles; cook mode, scaling and units; basic pantry, meal plan and shared lists; editorial CMS and moderation |
| **v1** | Run the kitchen | Barcode and receipt scanning; pantry-aware lists and search; send a list to a grocery cart; generated meal plans; AI assistant and adaptations; premium; mobile (native or PWA) |
| **v2** | Smart and social | Natural-language and photo search; price comparison, sales and coupons; waste and nutrition insights; remixes and challenges; creator revenue share; voice and smart displays |

## Recipe content and discovery

Every recipe is structured data, not a blob of text. That is what makes scaling, pantry matching, shopping lists and
nutrition possible.

### Recipe data model

| ID | Requirement | Phase |
| --- | --- | --- |
| RC-01 | Title, slug, summary, hero image, gallery, optional video | MVP |
| RC-02 | Ingredients parsed into quantity, unit, ingredient (linked to a canonical ingredient), preparation note and optional flag | MVP |
| RC-03 | Ingredient groups ("For the sauce") and step groups | MVP |
| RC-04 | Ordered steps with optional per-step photo, timer and ingredient references | MVP |
| RC-05 | Prep, cook, rest and total time; yield and serving count; difficulty | MVP |
| RC-06 | Taxonomy: cuisine, course, meal type, occasion, season, main ingredient, technique, equipment | MVP |
| RC-07 | Diet and allergen tags, computed from ingredients and editable by moderators | MVP |
| RC-08 | Nutrition per serving, computed from a nutrition database | v1 |
| RC-09 | Estimated cost per serving from regional grocery prices | v2 |
| RC-10 | Author, source (community, editorial, PantryPress, imported), test-kitchen status | MVP |
| RC-11 | Version history; a published recipe stays stable while edits are reviewed | v1 |
| RC-12 | schema.org Recipe markup on every recipe page | MVP |

### Search and filtering

| ID | Requirement | Phase |
| --- | --- | --- |
| SR-01 | Full-text search across titles, ingredients, tags and authors, with typo tolerance and synonyms ("courgette" = "zucchini") | MVP |
| SR-02 | Include and exclude ingredients ("chicken, no mushrooms") | MVP |
| SR-03 | Facets: time, rating, diet, allergen, cuisine, course, difficulty, equipment, calories | MVP |
| SR-04 | "Cook from my pantry": rank by share of ingredients already owned; show what's missing | v1 |
| SR-05 | Saved searches and alerts for new matches | v1 |
| SR-06 | Natural-language search ("something cozy with leftover rice under 30 minutes") | v2 |
| SR-07 | Search by photo of ingredients or a dish | v2 |

### Browse and collections

| ID | Requirement | Phase |
| --- | --- | --- |
| BR-01 | Home feed: trending, seasonal, editor picks, personalized "for you" | MVP |
| BR-02 | Category hubs (cuisine, ingredient, occasion) with SEO landing copy | MVP |
| BR-03 | User recipe box: save, organize into folders, private notes per recipe | MVP |
| BR-04 | Public and shared collections; follow a collection | v1 |
| BR-05 | Recipe import from any URL into the user's box (private), using schema.org data | v1 |
| BR-06 | Similar and "goes well with" recommendations on each recipe | v1 |

## Community and user-generated content

The community is the Allrecipes engine: reviews, photos and tweaks turn one recipe into a living page. Quality
controls keep it from turning into noise.

| ID | Requirement | Phase |
| --- | --- | --- |
| CM-01 | Recipe submission with a guided form, ingredient parser preview and photo upload | MVP |
| CM-02 | Paste or import text to draft a submission; AI cleans formatting before review | v1 |
| CM-03 | 5-star ratings with written reviews; one rating per user per recipe, editable | MVP |
| CM-04 | "I made it" check-ins with photos; made-it count shown on the recipe | MVP |
| CM-05 | Tweaks: structured modifications (swap, add, change amount, change time) shown as a filterable list | v1 |
| CM-06 | "Most helpful" review sorting by votes; filter reviews by tweaks, photos, diet | v1 |
| CM-07 | Q&A on each recipe; author and community answers, accepted answer | v1 |
| CM-08 | Public profiles: bio, avatar, recipes, reviews, made-it gallery, collections, badges | MVP |
| CM-09 | Follow cooks; activity feed of followed cooks' new recipes and made-its | v1 |
| CM-10 | Remix: fork a recipe into a new version with credit linking back to the original | v2 |
| CM-11 | Reputation and badges (first recipe, 100 reviews, top contributor, test-kitchen featured) | v1 |
| CM-12 | Cooking challenges and themed contests with a gallery and winners | v2 |
| CM-13 | Report content and users; block users; private profiles | MVP |
| CM-14 | Comment threads on recipes and articles, with threading and mentions | v1 |

## Editorial and premium content

Editorial is the Epicurious layer: tested recipes, technique and a trusted voice. It also gives the premium tier
something worth paying for.

| ID | Requirement | Phase |
| --- | --- | --- |
| ED-01 | Editorial recipes marked "Test-kitchen tested" with tester notes and a tested date | MVP |
| ED-02 | Articles: guides, roundups, technique explainers, ingredient deep dives, with embedded recipe cards | MVP |
| ED-03 | Video: step videos on recipes, short-form clips, longer technique lessons; captions required | v1 |
| ED-04 | Curated menus (Thanksgiving, date night, weeknight week) that add straight to a meal plan | v1 |
| ED-05 | Seasonal and holiday hubs scheduled ahead in the CMS | v1 |
| ED-06 | Cooking school: multi-lesson courses with progress tracking | v2 |
| ED-07 | Premium tier: ad-free, premium collections, advanced meal planning, AI assistant limits raised | v1 |
| ED-08 | Metered paywall on premium editorial with a configurable free-view count | v1 |
| ED-09 | Editorial contributor profiles and bylines; PantryPress creators can be bylined | MVP |
| ED-10 | Newsletter: weekly digest plus topic newsletters (weeknight, baking, healthy) | v1 |

## Cooking experience

The recipe page has to work with flour on your hands: big type, the screen stays on, one step at a time.

| ID | Requirement | Phase |
| --- | --- | --- |
| CK-01 | Scale servings up or down; quantities re-round to sensible kitchen units (no "0.33 eggs") | MVP |
| CK-02 | Toggle US customary and metric, including weight for baking | MVP |
| CK-03 | Cook mode: one step per screen, large text, screen wake lock, swipe or voice to advance | MVP |
| CK-04 | Inline step timers; several timers running at once with notifications | MVP |
| CK-05 | Ingredient check-off during prep (mise en place) | MVP |
| CK-06 | Substitutions per ingredient: community-sourced plus a curated table, flagged by diet and allergen | v1 |
| CK-07 | Nutrition panel per serving that updates when servings or substitutions change | v1 |
| CK-08 | Hands-free voice control in cook mode ("next", "repeat", "start timer") | v2 |
| CK-09 | Print view and "save as PDF" recipe card | MVP |
| CK-10 | Private notes and personal edits on any recipe, shown only to that user | v1 |
| CK-11 | Cast to TV and smart-display layouts | v2 |
| CK-12 | Equipment list with links to technique guides | v1 |

## Pantry management

The pantry is the differentiator: it powers "cook from what I have", trims shopping lists and cuts waste. It has to be
quick to keep accurate, or people abandon it.

| ID | Requirement | Phase |
| --- | --- | --- |
| PN-01 | Pantry inventory by location (pantry, fridge, freezer, spice rack, custom), each item linked to a canonical ingredient | MVP |
| PN-02 | Quantity, unit, purchase date, expiry or best-by date, optional price and store | MVP |
| PN-03 | Fast add: type-ahead, "staples" quick-pick list, voice add | MVP |
| PN-04 | Barcode scan to add a packaged item with brand and size | v1 |
| PN-05 | Receipt photo scan to add a whole shop at once, with a review step | v1 |
| PN-06 | Auto-add purchased items when a shopping list is checked off or a grocery order is delivered | v1 |
| PN-07 | Auto-deduct ingredients when a recipe is marked cooked; user confirms the amounts | v1 |
| PN-08 | "Always have" staples (salt, oil) that never trigger a shopping need unless marked low | MVP |
| PN-09 | Expiring-soon alerts with "use it up" recipe suggestions | v1 |
| PN-10 | Low-stock thresholds per item that add to the shopping list automatically | v1 |
| PN-11 | Shared household pantry with multiple members and real-time sync | v1 |
| PN-12 | Waste log (thrown out, expired) with monthly savings and waste summary | v2 |
| PN-13 | Smart-fridge and connected-device import, where a partner API exists | v2 |
| PN-14 | Leftovers tracking: a cooked dish becomes a pantry item with a use-by date | v2 |

## Shopping list management

One list for the whole household, built automatically from recipes and plans, minus what's already in the pantry.

| ID | Requirement | Phase |
| --- | --- | --- |
| SL-01 | Add a recipe's ingredients to a list in one tap; choose which ingredients to include | MVP |
| SL-02 | Merge duplicates across recipes with unit conversion (2 cups + 250 ml milk = one line) | MVP |
| SL-03 | Subtract what the pantry already holds; show "you have 1 of 3 needed" | v1 |
| SL-04 | Group by store aisle; user can reorder aisles per store | MVP |
| SL-05 | Multiple named lists (weekly shop, Costco, party) | MVP |
| SL-06 | Shared lists with real-time sync, who-added attribution and check-off by anyone | MVP |
| SL-07 | Free-text and non-food items (paper towels, dish soap) | MVP |
| SL-08 | Each line remembers which recipes it came from; removing a recipe removes its lines | v1 |
| SL-09 | Offline mode in store; syncs when back online | v1 |
| SL-10 | Estimated list total from partner prices; budget warning | v2 |
| SL-11 | Preferred brand and size per item, carried into grocery orders | v1 |
| SL-12 | Voice-assistant add ("add eggs to my list") via Alexa and Google Assistant | v2 |
| SL-13 | Recurring items that reappear every week or month | v1 |

## Online grocery and commerce integration

The shopping list ends in a cart at the user's store of choice, and PantryCooks earns a referral or affiliate fee.
Candidate partners are Instacart, Walmart, Kroger and Amazon Fresh; API access and terms for each are still to be
confirmed.

| ID | Requirement | Phase |
| --- | --- | --- |
| GR-01 | Connect a grocery account or pick a store by ZIP code | v1 |
| GR-02 | Send a shopping list or a single recipe to a partner cart in one action | v1 |
| GR-03 | Product matching: map each list line to a store product (brand, size, price), let the user swap, and remember choices | v1 |
| GR-04 | Live price and availability; flag out-of-stock lines with alternatives | v1 |
| GR-05 | "Shop this recipe" button on recipe pages for logged-out users | v1 |
| GR-06 | Compare cart totals across connected stores | v2 |
| GR-07 | Delivered order syncs back to the pantry (PN-06) | v2 |
| GR-08 | Sale and coupon awareness: suggest recipes using items on sale near the user | v2 |
| GR-09 | Affiliate links for equipment and specialty ingredients on recipe and article pages | MVP |
| GR-10 | Sponsored products and brand recipes, clearly labeled, with frequency caps | v1 |
| GR-11 | Attribution and revenue reporting per partner, recipe and creator | v1 |
| GR-12 | Abstraction layer so new grocery partners can be added without client changes | v1 |

## Meal planning

The meal plan is the weekly habit that ties everything together: plan the week, get a list, send it to a cart, and the
pantry stays current.

| ID | Requirement | Phase |
| --- | --- | --- |
| MP-01 | Weekly calendar with breakfast, lunch, dinner and snack slots; drag recipes in from anywhere | MVP |
| MP-02 | Generate the week's shopping list from the plan in one action, minus pantry stock | MVP |
| MP-03 | Household profile: members, servings per meal, diets, allergens, dislikes | v1 |
| MP-04 | Auto-generate a plan from goals: time per night, budget, diet, variety, use pantry first | v1 |
| MP-05 | Swap a single meal for alternatives that fit the same constraints | v1 |
| MP-06 | Leftover planning: cook once, schedule the leftovers later in the week | v1 |
| MP-07 | Ingredient overlap: favor recipes that share perishables to cut waste | v2 |
| MP-08 | Nutrition summary per day and week, against optional targets | v2 |
| MP-09 | Batch and meal-prep mode: a combined prep schedule for several recipes | v2 |
| MP-10 | Plan templates: save a week, reuse it, share it publicly | v1 |
| MP-11 | Shared household plan with comments and "who's cooking" assignment | v1 |
| MP-12 | Calendar export (iCal, Google Calendar) and reminders to thaw or marinate | v1 |
| MP-13 | Eating-out and skip markers so the list doesn't over-buy | MVP |

## AI-assisted features and Pantry family integration

AI helps people decide and adapt, and it never replaces tested or community-verified recipes without saying so. Any
AI-generated recipe is labeled and kept separate from tested content.

### AI features

| ID | Requirement | Phase |
| --- | --- | --- |
| AI-01 | Kitchen assistant chat on every recipe: "Can I use yogurt instead of sour cream?", "Make it for 2" | v1 |
| AI-02 | "What can I make?" from the pantry, with only existing recipes ranked by match | v1 |
| AI-03 | Recipe adaptation: make it vegan, gluten-free, lower-sodium or air-fryer, saved as a private labeled variant | v1 |
| AI-04 | Auto-tagging, ingredient parsing and nutrition estimation for submissions | MVP |
| AI-05 | Review summarization: "what most cooks changed" at the top of reviews | v1 |
| AI-06 | Meal-plan generation (MP-04) and smart swaps (MP-05) | v1 |
| AI-07 | Moderation assist: spam, toxicity and duplicate-recipe detection, with final calls made by humans | MVP |
| AI-08 | Image recognition for pantry add and dish search (SR-07) | v2 |
| AI-09 | Safety guardrails: allergen warnings stay visible on adapted recipes; no medical claims | MVP |

### Pantry family integration

| ID | Requirement | Phase |
| --- | --- | --- |
| PF-01 | One account across PantryPress, CreatorPantry and PantryCooks. MVP delivers the decision record and a stable external account id; single sign-on follows once the record is approved. | MVP |
| PF-02 | PantryPress creators syndicate recipes here with canonical links, attribution and an author profile | v1 |
| PF-03 | CreatorPantry publishes finished recipes directly to a creator's profile after review | v1 |
| PF-04 | Shared canonical ingredient and recipe schema across all three products | MVP |
| PF-05 | Creator analytics: views, saves, made-its, grocery conversions and revenue share per recipe | v2 |
| PF-06 | Community signals (ratings, tweaks, common substitutions) fed back to CreatorPantry to improve recipes | v2 |

## Accounts, monetization, admin and moderation

### Accounts and notifications

| ID | Requirement | Phase |
| --- | --- | --- |
| AC-01 | Sign up with email, Google and Apple | MVP |
| AC-02 | Household: invite members who share the pantry, lists and plan; roles of owner and member (moved from v1) | MVP |
| AC-03 | Preferences: diets, allergens, dislikes, skill level, units, household size, default store | MVP |
| AC-04 | Notification center plus push and email, with per-type controls (replies, followers, expiring items, plan reminders) | v1 |
| AC-05 | Data export and account deletion | MVP |

### Monetization

| ID | Requirement | Phase |
| --- | --- | --- |
| MN-01 | Display ads with a performance budget, no layout shift, and none in cook mode | MVP |
| MN-02 | Premium subscription, monthly and annual, with a free trial; web, iOS and Android billing | v1 |
| MN-03 | Grocery referral and affiliate revenue (GR-02, GR-09) | v1 |
| MN-04 | Sponsored content and brand partnerships with disclosure labels | v1 |
| MN-05 | Creator revenue share for syndicated PantryPress content | v2 |

### Admin, CMS and moderation

| ID | Requirement | Phase |
| --- | --- | --- |
| AD-01 | Editorial CMS: drafts, scheduling, workflow (writer, editor, test kitchen, publish), roles | MVP |
| AD-02 | Moderation queue for submissions, reviews, photos and reports, with AI pre-scoring (AI-07) | MVP |
| AD-03 | Canonical ingredient manager: synonyms, aisle, density for unit conversion, nutrition mapping, allergens | MVP |
| AD-04 | Taxonomy manager for tags, hubs and SEO landing copy | MVP |
| AD-05 | Duplicate-recipe detection and merge | v1 |
| AD-06 | User management: warnings, suspensions, shadow-ban, appeals | v1 |
| AD-07 | Home and hub layout curation with scheduling | v1 |
| AD-08 | Partner, ad and sponsored-placement management | v1 |
| AD-09 | Audit log of admin actions | MVP |

## Non-functional requirements

| ID | Area | Requirement | Phase |
| --- | --- | --- | --- |
| NF-01 | Platforms | Responsive web with server-side rendering for SEO at MVP; installable mobile in v1, native apps or a PWA (open question) | MVP, v1 |
| NF-02 | Performance | Recipe pages meet Core Web Vitals "good" (LCP < 2.5 s, INP < 200 ms, CLS < 0.1) on mid-range mobile, ads included | MVP |
| NF-03 | Search | Results returned in under 300 ms at p95 | MVP |
| NF-04 | Availability | 99.9% monthly uptime for core browsing, lists and plans | MVP |
| NF-05 | Sync | Shared lists and pantry update across household devices in under 2 s; offline edits merge without loss | MVP, v1 |
| NF-06 | SEO | schema.org Recipe, Article and Video markup; clean slugs; canonical URLs for syndicated content; XML sitemaps; image SEO | MVP |
| NF-07 | Accessibility | WCAG 2.2 AA, screen-reader-friendly recipe steps, captions on all video | MVP |
| NF-08 | Security | Secure sessions, MFA for admins, rate limiting, encrypted secrets, OWASP Top 10 coverage | MVP |
| NF-09 | Privacy | GDPR and CCPA consent and data rights; diet and allergen data treated as sensitive; no sale of personal data | MVP |
| NF-10 | Media | Image pipeline with responsive sizes and modern formats; CDN; video transcoding and adaptive streaming | MVP, v1 |
| NF-11 | Analytics | Event tracking across the funnel (view, save, plan, list, cart, cook), A/B testing, creator and partner dashboards | MVP, v1 |
| NF-12 | Internationalization | English and US units at launch; built ready for locales, metric defaults and regional grocery partners | MVP |
| NF-13 | Scale | Millions of recipes and tens of millions of reviews and pantry items without re-architecture | MVP |

## Open questions

- [ ] Register `pantrycooks.com` (unregistered when checked on 2026-12-01) and confirm the brand
- [ ] Which grocery partners to launch with, and their API access, terms and revenue share
- [ ] Nutrition data source (USDA FoodData Central vs. a licensed database) and its cost
- [ ] Barcode product data source (Open Food Facts vs. a licensed source)
- [ ] Premium price points, trial length, and which features sit behind the paywall
- [ ] Seed content strategy for launch: test-kitchen output, PantryPress syndication, licensed recipes
- [ ] Mobile in v1: a PWA scoped to the signed-in app (recommended) or native apps
- [ ] Policy on AI-adapted recipes appearing in public search results (default: never)
- [ ] Which component issues service-to-service tokens (proposed: the gateway's internal token endpoint)
- [ ] Target launch markets beyond the US
- [ ] Success-metric targets for the goals table

## Decided

- [x] Working name **PantryCooks** (2026-12-01)
- [x] Households in the MVP; AC-02 retagged (2026-12-01)
- [x] Same stack and Claude toolkit as CreatorPantry, in a new repository (2026-12-01)
- [x] Services, one per bounded context, with a schema each in one SQL database and Azure Service Bus between them
      (2026-12-01)
- [x] Public pages rendered by Angular SSR behind the gateway (2026-12-01)
- [x] Identity copies CreatorPantry's B-13; cross-product sign-on is a later decision record (2026-12-01)
- [x] Design system colors from the PantryCooks logo, Fredoka and DM Sans, light and dark themes (2026-12-01)
