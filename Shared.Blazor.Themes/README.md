# Shared Blazor themes

The host chooses a palette. Components use CSS variables by name. This Razor class library has no dependency on MovieAPI or any application service.

## Try it in MovieAPI

Change `"Theme": "dark"` to `"Theme": "light"` in [appsettings.json](../MovieApi.Blazor/appsettings.json) and reload the page. This setting applies to the whole app. A missing or unrecognized value uses dark.

For a temporary experiment, open the browser's developer tools, select the `<html>` element in **Elements**, and edit `data-theme` from `dark` to `light`. The browser repaints using the styles already loaded. Reload to restore the host setting.

## Follow one color from C# to pixels

1. [App.razor](../MovieApi.Blazor/Components/App.razor) reads the configuration and renders `<html data-theme="dark">`. The `<ThemeStyles />` component in the head emits ordinary stylesheet links.
2. The browser matches `:root` to the HTML element. [dark.css](wwwroot/colors/dark.css) sets `--surface` there. [light.css](wwwroot/colors/light.css) supplies a later value when the root has `data-theme="light"`.
3. CSS custom properties pass down through the HTML elements. When you open a movie, [Modal.razor.css](../Shared.Blazor.Components/Common/Modal.razor.css) uses `background: var(--surface, Canvas)`. The browser uses the theme's surface color when available and the system canvas color otherwise.
4. The dialog's scoped CSS also uses `border-radius: var(--radius-dialog)`. Both palettes share that value from [foundations.css](wwwroot/foundations.css). At the default 16px root font size, `1rem` gives 16px corners.

| What gets painted | Variable | Dark | Light |
|---|---|---|---|
| Page background | `--canvas` | `#101115` | `#f4f5f8` |
| Dialog background | `--surface` | `#1b1d23` | `#ffffff` |
| Primary button and current page | `--accent` | `#ffda68` | `#734900` |

Blazor's scoped CSS limits which elements a component's selectors match. Those elements still inherit CSS variables. A Razor `Style` parameter picks the template that creates the HTML. The browser applies CSS to that HTML.

## Reuse in another Blazor Web App

Add a project reference from the host to [Shared.Blazor.Themes.csproj](Shared.Blazor.Themes.csproj). In the host's App.razor add `@using Shared.Blazor.Themes`, set the theme on the existing HTML element and place `<ThemeStyles />` before the host stylesheets.

```razor
@using Shared.Blazor.Themes

<html lang="en" data-theme="light">
<head>
    <base href="/" />
    <ThemeStyles />
    <link rel="stylesheet" href="@Assets["app.css"]" />
    @* Keep the host's existing scoped stylesheet and other head content. *@
</head>
@* Keep the host's existing body. *@
</html>
```

The library uses Blazor static web assets. The host needs its usual `app.MapStaticAssets()` registration. No theme service or JavaScript is needed.

Use `<ThemeStyles IncludeBaseStyles="false" />` for variables alone if the host already styles its own page, buttons, inputs and focus states. The optional [base stylesheet](wwwroot/base.css) applies globally.

## Make a change in one app

Override a value in the host's own stylesheet, loaded after the library. For example, give just this app squarer cards.

```css
:root {
    --radius-card: .25rem;
}
```

Edit the shared library when every consuming project should receive the change. To check palette consistency and variable names in this repository, run `node --test tools/Themes.test.mjs` from the repository root.
