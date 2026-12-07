# The seed recipes

Three editorial recipes for a developer's local `aspire run` (RP.1.10, PC-163), so the recipe page has something to
show and its structured data can be checked with Google's Rich Results test. They are development data only: no
migration seeds them, no deployment runs this, and the script refuses any gateway that is not on this machine.

| File | What it is |
| --- | --- |
| `recipes.mjs` | The three recipes, written for PantryCooks: a traybake with named ingredient and step groups, a vegan stew with plain ones, and cookies with a rest time and a measured batch. Between them they cover every part the recipe page draws. |
| `seed.mjs` | Signs in as an editor through the gateway, uploads one picture per recipe through Media's real pipeline, creates each recipe as a draft and publishes it. |

## The pictures

Each picture is a plate of round shapes drawn by the script and written as a PNG (1600 by 1200), so there is no
photograph anyone holds rights in and no image library to install. Its alt text says what is drawn — "A drawing: a
cream plate on a deep teal background, holding round shapes in…" — and nothing about food the pixels do not show
(`.claude/rules/media.md`). They are credited to PantryCooks.

## Running it

1. Start the application: `aspire run` from the repository root.
2. Have an account with the **Editor** role. There is no route that grants a role yet, so a new local account is
   made an editor by hand, exactly as the end-to-end journey does:
   1. Sign up at `https://localhost:<gateway port>/app/account/sign-up` and confirm the address from the email in
      Mailpit (the `mail` resource on the dashboard).
   2. Grant the role in your local database. The SQL password is in the AppHost's user secrets
      (`dotnet user-secrets list --project src/AppHost/PantryCooks.AppHost`, `Parameters:sql-password`); the SQL
      container's name is on the dashboard.

      ```text
      docker exec -it <sql container> /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "<sql-password>" -C -d pantrycooks -Q "INSERT INTO [identity].[AccountRoles] ([UserId], [RoleId]) SELECT [Id], '0193a6c0-0000-7000-8000-000000000002' FROM [identity].[Accounts] WHERE [Email] = 'you@example.com'"
      ```

      `0193a6c0-0000-7000-8000-000000000002` is the Editor role's fixed id, as Identity's migration seeds it.
3. Run the seed with that account, its password in the environment rather than on the command line:

   ```text
   PANTRYCOOKS_EDITOR_EMAIL=you@example.com PANTRYCOOKS_EDITOR_PASSWORD='…' node tools/recipe-seed/seed.mjs https://localhost:<gateway port>
   ```

   In PowerShell, set `$env:PANTRYCOOKS_EDITOR_EMAIL` and `$env:PANTRYCOOKS_EDITOR_PASSWORD` first.

It prints each recipe's page. A cold start can take a few minutes the first time: the scanner loads its signatures
before it accepts an upload, and a picture reaches Recipes by event before a recipe may name it, so the script waits
out both. Run it again and it publishes anything an earlier run left as a draft and skips what is published.

## Checking the structured data

Google's Rich Results test cannot reach `localhost`. Open a seed recipe's page, view its source, copy the whole
document and paste it into the test's **Code** tab (`https://search.google.com/test/rich-results`). Each seed recipe
should be eligible for the Recipe rich result. The page sends no rating, nutrition or video yet, so the test lists
those as optional fields that are missing (warnings, not errors).
