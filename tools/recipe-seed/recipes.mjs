// The seed recipes (RP.1.10, PC-163): three editorial recipes written for PantryCooks, for a developer's local run
// and for checking the recipe page and its structured data against Google's Rich Results test. Nothing here is
// copied from another site. Between them they cover what the page draws: named ingredient and step groups, plain
// ones, timers, a rest time, a measured batch, a vegan recipe and every taxonomy facet the starter catalogue offers.
//
// Each recipe is the editors' create request (`POST /api/v1/admin/recipes`) less its picture, which the seed adds
// once Media has made the picture ready, and a `picture` describing how to draw it.

const whole = (n) => ({ numerator: n, denominator: 1 });

export const SEED_RECIPES = [
  {
    picture: {
      background: [22, 79, 84],
      plate: [251, 246, 234],
      food: [
        [214, 158, 46],
        [196, 92, 38],
        [120, 150, 60],
        [229, 196, 110],
        [170, 60, 40],
      ],
      altText:
        'A drawing: a cream plate on a deep teal background, holding round shapes in gold, burnt orange, green and red.',
    },
    request: {
      title: 'Lemony Chicken and Potato Traybake',
      slug: 'lemony-chicken-and-potato-traybake',
      summary:
        'Crisp-skinned chicken thighs roasted on one pan with baby potatoes and red onion, finished with a bright lemon and garlic dressing.',
      times: { prepMinutes: 15, cookMinutes: 40, restMinutes: 5 },
      yield: { text: 'Serves 4', servings: 4 },
      difficulty: 'easy',
      taxonomy: {
        cuisines: ['mediterranean'],
        courses: ['main-dish'],
        mealTypes: ['dinner'],
        occasions: ['weeknight'],
        seasons: ['fall'],
        mainIngredients: ['chicken'],
        techniques: ['roasting'],
        equipment: ['sheet-pan'],
      },
      ingredientGroups: [
        {
          name: 'For the tray',
          lines: [
            '8 bone-in, skin-on chicken thighs',
            '1 1/2 lb baby potatoes, halved',
            '1 red onion, cut into wedges',
            '2 tbsp olive oil',
            '1 tsp kosher salt',
            '1/2 tsp black pepper',
          ].map((text) => ({ text })),
        },
        {
          name: 'For the dressing',
          lines: [
            '3 tbsp olive oil',
            '1 lemon, zested and juiced',
            '2 cloves garlic, grated',
            '1 tsp dried oregano',
            '2 tbsp chopped fresh parsley',
          ].map((text) => ({ text })),
        },
      ],
      stepGroups: [
        {
          name: 'Roast',
          steps: [
            {
              text: 'Heat the oven to 425°F. Toss the potatoes and onion with the 2 tablespoons of oil, the salt and the pepper on a large sheet pan.',
            },
            {
              text: 'Pat the chicken dry and nestle it, skin side up, among the vegetables. Roast until the skin is crisp and deep golden and the potatoes are tender, about 40 minutes.',
              timerSeconds: 2400,
            },
          ],
        },
        {
          name: 'Finish',
          steps: [
            { text: 'While the tray roasts, whisk together the dressing ingredients except the parsley.' },
            {
              text: 'Rest the tray for 5 minutes, then spoon the dressing over everything and scatter with the parsley.',
              timerSeconds: 300,
            },
          ],
        },
      ],
    },
  },
  {
    picture: {
      background: [239, 230, 208],
      plate: [255, 255, 255],
      food: [
        [214, 168, 92],
        [64, 120, 60],
        [190, 70, 50],
        [222, 186, 120],
        [90, 140, 70],
      ],
      altText: 'A drawing: a white plate on a warm cream background, holding round shapes in tan, green and tomato red.',
    },
    request: {
      title: 'Chickpea and Spinach Skillet Stew',
      slug: 'chickpea-and-spinach-skillet-stew',
      summary:
        'Chickpeas simmered with tomatoes, cumin and smoked paprika, with a big handful of spinach folded in at the end. A pantry dinner in half an hour.',
      times: { prepMinutes: 10, cookMinutes: 25 },
      yield: { servings: 4 },
      difficulty: 'easy',
      taxonomy: {
        cuisines: ['middle-eastern'],
        courses: ['main-dish'],
        mealTypes: ['dinner', 'lunch'],
        occasions: ['weeknight', 'meal-prep'],
        seasons: ['winter'],
        mainIngredients: ['beans-legumes'],
        techniques: ['stewing'],
        equipment: ['cast-iron-skillet'],
      },
      ingredientGroups: [
        {
          lines: [
            '2 tbsp olive oil',
            '1 yellow onion, diced',
            '3 cloves garlic, sliced',
            '1 tsp ground cumin',
            '1 tsp smoked paprika',
            '2 cans (15 oz each) chickpeas, drained and rinsed',
            '1 can (14.5 oz) diced tomatoes',
            '1 cup vegetable broth',
            '5 oz baby spinach',
            '1/2 tsp kosher salt',
            'Lemon wedges, to serve',
          ].map((text) => ({ text })),
        },
      ],
      stepGroups: [
        {
          steps: [
            {
              text: 'Warm the oil in a large skillet over medium heat and cook the onion until soft, about 6 minutes.',
              timerSeconds: 360,
            },
            { text: 'Stir in the garlic, cumin and paprika and cook for 1 minute.', timerSeconds: 60 },
            {
              text: 'Add the chickpeas, tomatoes, broth and salt. Simmer until slightly thickened, about 15 minutes.',
              timerSeconds: 900,
            },
            { text: 'Fold in the spinach a handful at a time until it wilts. Serve with the lemon wedges.' },
          ],
        },
      ],
    },
  },
  {
    picture: {
      background: [196, 92, 38],
      plate: [251, 246, 234],
      food: [
        [176, 120, 60],
        [150, 100, 50],
        [190, 140, 80],
        [160, 110, 56],
        [200, 150, 90],
      ],
      altText:
        'A drawing: a cream plate on a burnt orange background, holding round shapes in several shades of golden brown.',
    },
    request: {
      title: 'Brown Butter Oat Cookies',
      slug: 'brown-butter-oat-cookies',
      summary:
        'Chewy oat cookies made with butter browned until it smells of toasted nuts. The dough chills for half an hour, so the cookies hold their shape.',
      times: { prepMinutes: 20, cookMinutes: 12, restMinutes: 40 },
      yield: {
        text: 'About 24 cookies',
        batch: { quantity: { kind: 'range', low: whole(22), high: whole(26) }, unitText: 'cookies' },
      },
      difficulty: 'medium',
      taxonomy: {
        cuisines: ['american'],
        courses: ['dessert'],
        mealTypes: ['snack'],
        occasions: ['potluck'],
        mainIngredients: ['grains'],
        techniques: ['baking'],
        equipment: [],
      },
      ingredientGroups: [
        {
          lines: [
            '1/2 cup unsalted butter',
            '3/4 cup packed light brown sugar',
            '1 large egg',
            '1 tsp vanilla extract',
            '1 cup all-purpose flour',
            '1/2 tsp baking soda',
            '1/2 tsp kosher salt',
            '1 1/2 cups old-fashioned rolled oats',
          ].map((text) => ({ text })),
        },
      ],
      stepGroups: [
        {
          steps: [
            {
              text: 'Melt the butter in a small saucepan over medium heat, swirling, until it foams and smells nutty, 4 to 5 minutes. Pour it into a large bowl and let it cool for 10 minutes.',
              timerSeconds: 600,
            },
            { text: 'Whisk in the brown sugar, then the egg and vanilla.' },
            {
              text: 'Stir in the flour, baking soda and salt, then the oats. Cover and chill the dough for 30 minutes.',
              timerSeconds: 1800,
            },
            {
              text: 'Heat the oven to 350°F. Scoop tablespoons of dough onto lined baking sheets, 2 inches apart, and bake until the edges are golden, 10 to 12 minutes.',
              timerSeconds: 660,
            },
            { text: 'Let the cookies cool on the sheets for 5 minutes before moving them to a rack.', timerSeconds: 300 },
          ],
        },
      ],
    },
  },
];
