using MelonLoader;
using Il2CppScheduleOne.UI.Phone.ProductManagerApp;
using Il2CppScheduleOne.Product;
using Il2CppScheduleOne.StationFramework;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.Core.Items.Framework;
using Object = UnityEngine.Object;
using HarmonyPatch = HarmonyLib.HarmonyPatch;
using UnityEngine;
using UnityEngine.UI;

[assembly: MelonInfo(typeof(ExpandRecipe.Main), "ExpandRecipe - Fixed", "1.2.0", "Robb Manes, Fixed by Owryn", "https://github.com/Owryn/Schedule1_ExpandRecipe")]
[assembly: MelonGame("TVGS", "Schedule I")]
[assembly: MelonOptionalDependencies("ModManager&PhoneApp")]

namespace ExpandRecipe
{
    public class Main : MelonMod
    {
        public struct ExpandedItem
        {
            public StationRecipe.IngredientQuantity Original;
            public float EffectiveQuantity;
        }

        public const string MixerCloneName = "ExpandedRecipeRowMixer";
        private const string ModManagerName = "Mod Manager & Phone App";

        public static int MaxRecipeDepth = 15;
        public static float MaxIconSize = 26f;
        public static float MinIconSize = 8f;
        public static float IconSpacing = 3f;
        public static float SeparatorRatio = 0.5f;
        public static bool ShowCostAndProfit = true;
        public static bool HideWhenSameAsGame = true;
        public static bool LogExpansions = false;
        public static int MaxRecipesShown = 32;

        private static MelonPreferences_Entry<bool> prefShowCostAndProfit;
        private static MelonPreferences_Entry<bool> prefHideWhenSameAsGame;
        private static MelonPreferences_Entry<float> prefMaxIconSize;
        private static MelonPreferences_Entry<float> prefMinIconSize;
        private static MelonPreferences_Entry<float> prefIconSpacing;
        private static MelonPreferences_Entry<float> prefSeparatorRatio;
        private static MelonPreferences_Entry<int> prefMaxRecipeDepth;
        private static MelonPreferences_Entry<int> prefMaxRecipesShown;
        private static MelonPreferences_Entry<bool> prefLogExpansions;

        private bool modManagerFound;

        public string testedVersion = "0.4.6f13";
        public static ProductManager productManager;
        public static ProductManagerApp productManagerApp;

        public override void OnInitializeMelon()
        {
            MelonLogger.Msg($"Tested on Schedule I version \"{testedVersion}\"");

            SetupPreferences();
            ApplyPreferences();
            TrySubscribeToModManager();
        }

        public override void OnDeinitializeMelon()
        {
            if (modManagerFound)
            {
                UnsubscribeFromModManager();
            }
        }

        private void SetupPreferences()
        {
            MelonPreferences_Category display = MelonPreferences.CreateCategory("ExpandRecipe-Fixed_01_Display", "Display");
            prefShowCostAndProfit = display.CreateEntry("ShowCostAndProfit", true, "Show cost and profit",
                "Adds cost, sale value and profit to the final product tooltip.");
            prefHideWhenSameAsGame = display.CreateEntry("HideWhenSameAsGame", true, "Hide when identical",
                "Hides the expanded list when it matches the recipes the game already shows.");

            MelonPreferences_Category layout = MelonPreferences.CreateCategory("ExpandRecipe-Fixed_02_Layout", "Layout");
            prefMaxIconSize = layout.CreateEntry("MaxIconSize", 26f, "Maximum icon size",
                "Icons never grow past this, in pixels.");
            prefMinIconSize = layout.CreateEntry("MinIconSize", 8f, "Minimum icon size",
                "Icons never shrink below this, so a long recipe overflows instead of vanishing.");
            prefIconSpacing = layout.CreateEntry("IconSpacing", 3f, "Spacing between icons",
                "Gap left between each icon, in pixels.");
            prefSeparatorRatio = layout.CreateEntry("SeparatorRatio", 0.5f, "Separator width",
                "Width of the + and arrow as a fraction of an icon.");

            MelonPreferences_Category advanced = MelonPreferences.CreateCategory("ExpandRecipe-Fixed_03_Advanced", "Advanced");
            prefMaxRecipesShown = advanced.CreateEntry("MaxRecipesShown", 32, "Maximum recipes shown",
                "Caps how many expanded recipes get drawn for one product.");
            prefMaxRecipeDepth = advanced.CreateEntry("MaxRecipeDepth", 15, "Maximum recursion depth",
                "Safety limit while walking the recipe tree.");
            prefLogExpansions = advanced.CreateEntry("LogExpansions", false, "Write expansions to the log",
                "Prints every expanded recipe to the console. Only useful when reporting a problem.");
        }

        private static void ApplyPreferences()
        {
            if (prefShowCostAndProfit == null)
            {
                return;
            }

            ShowCostAndProfit = prefShowCostAndProfit.Value;
            HideWhenSameAsGame = prefHideWhenSameAsGame.Value;

            MaxIconSize = Math.Max(4f, prefMaxIconSize.Value);
            MinIconSize = Math.Max(1f, prefMinIconSize.Value);
            IconSpacing = Math.Max(0f, prefIconSpacing.Value);
            SeparatorRatio = Math.Min(1f, Math.Max(0.1f, prefSeparatorRatio.Value));
            MaxRecipeDepth = Math.Max(1, prefMaxRecipeDepth.Value);
            MaxRecipesShown = Math.Max(1, prefMaxRecipesShown.Value);
            LogExpansions = prefLogExpansions.Value;

            if (MinIconSize > MaxIconSize)
            {
                MinIconSize = MaxIconSize;
            }
        }

        private void TrySubscribeToModManager()
        {
            try
            {
                modManagerFound = MelonBase.RegisteredMelons.Any(m => m?.Info?.Name == ModManagerName);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"Could not check for the mod manager: {ex.Message}");
                modManagerFound = false;
            }

            if (!modManagerFound)
            {
                MelonLogger.Msg("Mod manager not found, settings come from MelonPreferences.cfg only");
                return;
            }

            SubscribeToModManager();
        }

        private void SubscribeToModManager()
        {
            try
            {
                ModManagerPhoneApp.ModSettingsEvents.OnPhonePreferencesSaved += OnSettingsSaved;
                ModManagerPhoneApp.ModSettingsEvents.OnMenuPreferencesSaved += OnSettingsSaved;
                MelonLogger.Msg("Settings are configurable through the mod manager");
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"Failed to subscribe to the mod manager: {ex}");
                modManagerFound = false;
            }
        }

        private void UnsubscribeFromModManager()
        {
            try
            {
                ModManagerPhoneApp.ModSettingsEvents.OnPhonePreferencesSaved -= OnSettingsSaved;
                ModManagerPhoneApp.ModSettingsEvents.OnMenuPreferencesSaved -= OnSettingsSaved;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"Ignoring error while unsubscribing: {ex.Message}");
            }
        }

        private static void OnSettingsSaved()
        {
            ApplyPreferences();
            RefreshOpenPanel();
        }

        private static void RefreshOpenPanel()
        {
            if (productManagerApp == null)
            {
                return;
            }

            try
            {
                ProductEntry selected = productManagerApp.selectedEntry;
                ProductAppDetailPanel panel = productManagerApp.DetailPanel;

                if (selected == null || panel == null || !panel.gameObject.activeInHierarchy)
                {
                    return;
                }

                productManagerApp.SelectProduct(selected);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"Could not redraw the open panel: {ex.Message}");
            }
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            if (sceneName == "Main")
            {
                // Make sure we can find the ProductManager
                try
                {
                    productManager = Object.FindObjectsOfType<ProductManager>()[0];
                }
                catch (Exception ex)
                {
                    MelonLogger.Error($"Failed to find base Product Manager: {ex}");
                }
            }
            base.OnSceneWasLoaded(buildIndex, sceneName);
        }

        /* Product Recipe Handling */
        // ProductDefinition.Recipes contains a List<StationRecipe>
        // Multiple recipe lists can exist for a single ProductDefinition
        // Each StationRecipe contains a StationRecipe.IngredientQuantity
        // Each IngredientQuantity needs to be evaluated as either a base ingredient or a product
        // If it's a product, we need to recurse again

        // Public method to present the lists
        public static List<List<ExpandedItem>> GetExpandedRecipes(ProductEntry productEntry)
        {
            if (productManager == null || productEntry == null || productEntry.Definition == null)
            {
                return new List<List<ExpandedItem>>();
            }

            Il2CppSystem.Collections.Generic.List<StationRecipe> baseRecipes = productEntry.Definition.Recipes;
            List<string> visitedIds = new List<string> { productEntry.Definition.ID };

            return GetExpandedRecipesInternal(baseRecipes, visitedIds, 0);
        }

        public static ItemDefinition GetIngredientItem(StationRecipe.IngredientQuantity ingredient)
        {
            if (ingredient.Items != null && ingredient.Items.Count > 0)
            {
                return ingredient.Items[0];
            }

            return ingredient.Item;
        }

        // Take a starting productDefintion and return a properly ordered list of *all* possible recipes
        // Each item in the returned list should be an ordered path to the same product
        private static List<List<ExpandedItem>> GetExpandedRecipesInternal(Il2CppSystem.Collections.Generic.List<StationRecipe> baseRecipes, List<string> visitedIds, int depth)
        {
            // Unsure why this must be the case, check compatibility?
            List<List<ExpandedItem>> retList = new();

            // No recipes means we bail early
            if (baseRecipes == null || baseRecipes.Count <= 0 || depth > MaxRecipeDepth)
            {
                return retList;
            }

            foreach (StationRecipe recipe in baseRecipes)
            {
                if (IsSelfProducing(recipe))
                {
                    continue;
                }

                // Order our list to be base mixers first, always
                // Not doing this causes out-of-order problems
                // No List.OrderBy in IL2Cpp?
                List<StationRecipe.IngredientQuantity> sortedIngredients = new List<StationRecipe.IngredientQuantity>();
                bool hasProduct = false;

                foreach (StationRecipe.IngredientQuantity ingredient in recipe.Ingredients)
                {
                    if (GetIngredientItem(ingredient).Category == EItemCategory.Product)
                    {
                        sortedIngredients = sortedIngredients.Append(ingredient).ToList();
                        hasProduct = true;
                    }
                    else
                    {
                        sortedIngredients = sortedIngredients.Prepend(ingredient).ToList();
                    }
                }

                if (!hasProduct)
                {
                    retList.Add(BuildLeaf(null, sortedIngredients));
                    continue;
                }

                foreach (StationRecipe.IngredientQuantity ingredient in sortedIngredients)
                {
                    ItemDefinition ingredientItem = GetIngredientItem(ingredient);
                    if (ingredientItem.Category != EItemCategory.Product)
                    {
                        continue;
                    }

                    Func<ProductDefinition, bool> value = x => x.ID == ingredientItem.ID;
                    ProductDefinition product = productManager.AllProducts.Find(value);

                    if (product == null || product.Recipes == null || product.Recipes.Count <= 0 || visitedIds.Contains(ingredientItem.ID))
                    {
                        retList.Add(BuildLeaf(ingredient, sortedIngredients));
                        continue;
                    }

                    List<string> nextVisited = new List<string>(visitedIds);
                    nextVisited.Add(ingredientItem.ID);

                    for (int i = 0; i < product.Recipes.Count; i++)
                    {
                        StationRecipe subRecipe = product.Recipes[i];
                        if (IsSelfProducing(subRecipe))
                        {
                            continue;
                        }

                        Il2CppSystem.Collections.Generic.List<StationRecipe> single = new Il2CppSystem.Collections.Generic.List<StationRecipe>();
                        single.Add(subRecipe);

                        float produced = (subRecipe.Product != null && subRecipe.Product.Quantity > 0) ? subRecipe.Product.Quantity : 1f;
                        float ratio = (ingredient.Quantity > 0 ? ingredient.Quantity : 1f) / produced;

                        foreach (List<ExpandedItem> branch in GetExpandedRecipesInternal(single, nextVisited, depth + 1))
                        {
                            List<ExpandedItem> merged = new List<ExpandedItem>();

                            foreach (ExpandedItem item in branch)
                            {
                                merged.Add(new ExpandedItem { Original = item.Original, EffectiveQuantity = item.EffectiveQuantity * ratio });
                            }

                            foreach (StationRecipe.IngredientQuantity other in sortedIngredients)
                            {
                                if (other != ingredient)
                                {
                                    merged.Add(new ExpandedItem { Original = other, EffectiveQuantity = other.Quantity });
                                }
                            }

                            retList.Add(merged);
                        }
                    }
                }
            }

            return retList;
        }

        private static List<ExpandedItem> BuildLeaf(StationRecipe.IngredientQuantity baseIngredient, List<StationRecipe.IngredientQuantity> ingredients)
        {
            List<ExpandedItem> leaf = new List<ExpandedItem>();

            if (baseIngredient != null)
            {
                leaf.Add(new ExpandedItem { Original = baseIngredient, EffectiveQuantity = baseIngredient.Quantity });
            }

            foreach (StationRecipe.IngredientQuantity ingredient in ingredients)
            {
                if (ingredient != baseIngredient)
                {
                    leaf.Add(new ExpandedItem { Original = ingredient, EffectiveQuantity = ingredient.Quantity });
                }
            }

            return leaf;
        }

        private static bool IsSelfProducing(StationRecipe recipe)
        {
            if (recipe.Product == null || recipe.Product.Item == null)
            {
                return false;
            }

            foreach (StationRecipe.IngredientQuantity ingredient in recipe.Ingredients)
            {
                ItemDefinition item = GetIngredientItem(ingredient);
                if (item != null && item.ID == recipe.Product.Item.ID)
                {
                    return true;
                }
            }

            return false;
        }

        public static float GetRecipeCost(List<ExpandedItem> expandedRecipe, out string breakdown)
        {
            float cost = 0f;
            string details = "";

            for (int i = 1; i < expandedRecipe.Count; i++)
            {
                ExpandedItem item = expandedRecipe[i];
                ItemDefinition definition = GetIngredientItem(item.Original);
                if (definition == null)
                {
                    continue;
                }

                StorableItemDefinition storable = definition.TryCast<StorableItemDefinition>();
                if (storable == null)
                {
                    continue;
                }

                float line = storable.BasePurchasePrice * item.EffectiveQuantity;
                cost += line;
                details += $"\n{definition.Name}: ${line:F2} (x{item.EffectiveQuantity:0.##} @ ${storable.BasePurchasePrice:0.##})";
            }

            breakdown = details.Length > 0 ? "\n-- Breakdown --" + details : "";
            return cost;
        }

        /* UI and ProductManagerApp Handling */
        public static GameObject CreateExpandedRecipesTextUIGameObject(GameObject gameObjectToClone, GameObject parentGameObject)
        {
            GameObject expandedRecipesTextUI;
            Transform expandedRecipesTextUITransform = parentGameObject.transform.Find("ExpandedRecipesText");
            if (expandedRecipesTextUITransform == null)
            {
                expandedRecipesTextUI = GameObject.Instantiate(gameObjectToClone, parentGameObject.transform).gameObject;
                expandedRecipesTextUI.name = "ExpandedRecipesText";

                Text label = expandedRecipesTextUI.GetComponent<Text>();
                if (label == null)
                {
                    label = expandedRecipesTextUI.GetComponentInChildren<Text>();
                }

                if (label != null)
                {
                    label.text = "Expanded Recipe(s)";
                }
            }
            else
            {
                expandedRecipesTextUI = expandedRecipesTextUITransform.gameObject;
            }

            expandedRecipesTextUI.gameObject.SetActive(true);

            return expandedRecipesTextUI;
        }

        public const string ExpandedRecipeName = "ExpandedRecipeRow";

        public static void ClearExpandedRecipes(GameObject parentGameObject)
        {
            int childCount = parentGameObject.transform.GetChildCount();
            for (int i = childCount - 1; i >= 0; i--)
            {
                var child = parentGameObject.transform.GetChild(i);
                if (child.gameObject.name.StartsWith(ExpandedRecipeName))
                {
                    GameObject.Destroy(child.gameObject);
                }
            }
        }

        private static void AddExtraMixer(ProductRecipe row, ItemDefinition mixer, string tooltipText, ref int insertAt)
        {
            Transform mixerSlot = row._mixerIcon.transform;
            Transform rowTransform = mixerSlot.parent;
            int mixerIndex = mixerSlot.GetSiblingIndex();

            if (mixerIndex > 0)
            {
                Transform separator = rowTransform.GetChild(mixerIndex - 1);
                if (separator.gameObject != row._productIcon.gameObject)
                {
                    insertAt++;
                    GameObject.Instantiate(separator.gameObject, rowTransform).transform.SetSiblingIndex(insertAt);
                }
            }

            insertAt++;
            GameObject mixerClone = GameObject.Instantiate(mixerSlot.gameObject, rowTransform);
            mixerClone.name = MixerCloneName;
            mixerClone.transform.SetSiblingIndex(insertAt);

            Image icon = mixerClone.GetComponent<Image>();
            if (icon != null)
            {
                icon.sprite = mixer.Icon;
                icon.preserveAspect = true;
            }

            Il2CppScheduleOne.UI.Tooltips.Tooltip tooltip = mixerClone.GetComponent<Il2CppScheduleOne.UI.Tooltips.Tooltip>();
            if (tooltip != null)
            {
                tooltip.text = tooltipText;
            }
        }

        private static void ApplyRowLayout(ProductRecipe row)
        {
            Transform holder = row._mixerIcon != null ? row._mixerIcon.transform.parent : null;
            if (holder == null)
            {
                return;
            }

            HorizontalLayoutGroup layout = holder.gameObject.GetComponent<HorizontalLayoutGroup>();
            if (layout == null)
            {
                layout = holder.gameObject.AddComponent<HorizontalLayoutGroup>();
            }

            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.spacing = IconSpacing;
            layout.childScaleWidth = false;
            layout.childScaleHeight = false;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            List<Transform> icons = new List<Transform>();
            List<Transform> separators = new List<Transform>();

            int childCount = holder.GetChildCount();
            for (int i = 0; i < childCount; i++)
            {
                Transform child = holder.GetChild(i);
                if (!child.gameObject.activeSelf)
                {
                    continue;
                }

                if (IsIconSlot(row, child))
                {
                    icons.Add(child);
                }
                else
                {
                    separators.Add(child);
                }
            }

            int slots = icons.Count + separators.Count;
            if (slots <= 0)
            {
                return;
            }

            RectTransform holderRect = holder.GetComponent<RectTransform>();
            float available = holderRect != null ? holderRect.rect.width : 0f;
            float size = MaxIconSize;

            if (available > 0f)
            {
                float usable = available - (IconSpacing * (slots - 1));
                float weight = icons.Count + (separators.Count * SeparatorRatio);
                if (usable > 0f && weight > 0f)
                {
                    size = Math.Min(MaxIconSize, usable / weight);
                }

                size = Math.Max(size, MinIconSize);
            }

            foreach (Transform child in icons)
            {
                SetSlotSize(child, size, size);
            }

            foreach (Transform child in separators)
            {
                SetSlotSize(child, size * SeparatorRatio, size);
            }
        }

        private static bool IsIconSlot(ProductRecipe row, Transform child)
        {
            if (child.gameObject.name == MixerCloneName)
            {
                return true;
            }

            if (row._productIcon != null && child == row._productIcon.transform)
            {
                return true;
            }

            if (row._mixerIcon != null && child == row._mixerIcon.transform)
            {
                return true;
            }

            return row._outputIcon != null && child == row._outputIcon.transform;
        }

        private static void SetSlotSize(Transform child, float width, float height)
        {
            Image image = child.GetComponent<Image>();
            if (image != null)
            {
                image.preserveAspect = true;
            }

            LayoutElement element = child.gameObject.GetComponent<LayoutElement>();
            if (element == null)
            {
                element = child.gameObject.AddComponent<LayoutElement>();
            }

            element.preferredWidth = width;
            element.preferredHeight = height;
            element.flexibleWidth = 0f;
            element.flexibleHeight = 0f;
        }

        public static void CreateExpandedRecipeUIGameObject(ProductRecipe rowToClone, GameObject parentGameObject, List<ExpandedItem> expandedRecipe, StationRecipe.ItemQuantity finalProduct, ProductDefinition definition)
        {
            ProductRecipe row = GameObject.Instantiate(rowToClone.gameObject, parentGameObject.transform).GetComponent<ProductRecipe>();
            row.gameObject.name = ExpandedRecipeName;
            row.gameObject.SetActive(true);

            // First ingredient on the list is the base product
            ExpandedItem baseItem = expandedRecipe[0];
            ItemDefinition baseProduct = GetIngredientItem(baseItem.Original);
            row.SetProduct(baseProduct.Icon, $"{baseProduct.Name} (x{baseItem.EffectiveQuantity:0.##})");

            string outputTooltip = finalProduct.Item.Name;

            if (ShowCostAndProfit)
            {
                string breakdown;
                float cost = GetRecipeCost(expandedRecipe, out breakdown);
                float produced = finalProduct.Quantity > 0 ? finalProduct.Quantity : 1;
                float revenue = definition.MarketValue * produced;
                float profit = revenue - cost;

                outputTooltip = $"{finalProduct.Item.Name}\nCost: ${cost:F2}\nSells for: ${revenue:F2}\nProfit: ${profit:F2}{breakdown}";
            }

            row.SetOutput(finalProduct.Item.Icon, outputTooltip);

            if (expandedRecipe.Count < 2)
            {
                row._mixerIcon.gameObject.SetActive(false);
                ApplyRowLayout(row);
                return;
            }

            int insertAt = row._mixerIcon.transform.GetSiblingIndex();

            for (int i = 1; i < expandedRecipe.Count; i++)
            {
                ExpandedItem mix = expandedRecipe[i];
                ItemDefinition mixer = GetIngredientItem(mix.Original);
                string tooltipText = $"{mixer.Name} (x{mix.EffectiveQuantity:0.##})";

                if (i == 1)
                {
                    row.SetMixer(mixer.Icon, tooltipText);
                    continue;
                }

                AddExtraMixer(row, mixer, tooltipText, ref insertAt);
            }

            ApplyRowLayout(row);
        }


        private static bool IsSameAsGameRecipes(ProductEntry productEntry, List<List<ExpandedItem>> expandedRecipes)
        {
            Il2CppSystem.Collections.Generic.List<StationRecipe> recipes = productEntry.Definition.Recipes;

            if (recipes.Count != expandedRecipes.Count)
            {
                return false;
            }

            for (int i = 0; i < recipes.Count; i++)
            {
                if (recipes[i].Ingredients.Count != expandedRecipes[i].Count)
                {
                    return false;
                }
            }

            return true;
        }

        public static void BuildUIWithRecipe(ProductEntry productEntry, List<List<ExpandedItem>> expandedRecipes, ProductAppDetailPanel detailPanel)
        {
            // Get the first product in the first recipe to convert to IngredientQuantity
            var product = productEntry.Definition.Recipes[0].Product;

            ProductRecipe rowToCloneUI = detailPanel.RecipeEntries[0];
            GameObject recipesContainerUI = rowToCloneUI.transform.parent.gameObject;

            Transform existingLabel = recipesContainerUI.transform.Find("ExpandedRecipesText");

            if (HideWhenSameAsGame && IsSameAsGameRecipes(productEntry, expandedRecipes))
            {
                if (existingLabel != null)
                {
                    existingLabel.gameObject.SetActive(false);
                }

                return;
            }

            CreateExpandedRecipesTextUIGameObject(detailPanel.RecipesLabel.gameObject, recipesContainerUI);

            // The recipesContainer rect holds 20 default recipes, and we need to add/manage just our own
            int drawn = 0;

            foreach (List<ExpandedItem> expandedRecipe in expandedRecipes)
            {
                if (expandedRecipe.Count <= 0)
                {
                    continue;
                }

                if (drawn >= MaxRecipesShown)
                {
                    break;
                }

                CreateExpandedRecipeUIGameObject(rowToCloneUI, recipesContainerUI, expandedRecipe, product, productEntry.Definition);
                drawn++;
            }
        }
    }

    /* Unity and GameObject extensions */
    public static class GameObjectExtensions
    {
        public static void DestroyChildren(this GameObject thisGameObject)
        {
            int childCount = thisGameObject.transform.GetChildCount();
            for (int i = childCount - 1; i >= 0; i--)
            {
                var child = thisGameObject.transform.GetChild(i);
                GameObject.Destroy(child.gameObject);
            }
        }
    }

    /* Harmony Patches and Injections/Event Handling */
    // Patch the products selected in the ProductManagerApp
    [HarmonyPatch(typeof(ProductManagerApp), "SelectProduct")]
    public static class ProductManager_SelectProduct_Patch
    {
        public static void Prefix(ProductManagerApp __instance, ProductEntry entry)
        {
            List<List<Main.ExpandedItem>> expandedRecipesList;
            ProductAppDetailPanel detailPanel;
            Main.productManagerApp = __instance;

            if (entry.Definition == null || entry.Definition.Recipes == null || entry.Definition.Recipes.Count <= 0)
            {
                return;
            }

            // Set up the Phone UI
            // We have to do this early to clear existing ExpandedUI entries if they exist
            try
            {
                detailPanel = __instance.DetailPanel;
                if (detailPanel == null)
                {
                    MelonLogger.Error("Can't find the DetailPanel on the ProductManagerApp");
                    return;
                }

                if (detailPanel.RecipeEntries == null || detailPanel.RecipeEntries.Length <= 0)
                {
                    MelonLogger.Error("DetailPanel has no RecipeEntries to work from");
                    return;
                }

                if (detailPanel.RecipesLabel == null)
                {
                    MelonLogger.Error("Can't find the RecipesLabel on the DetailPanel");
                    return;
                }

                Main.ClearExpandedRecipes(detailPanel.RecipeEntries[0].transform.parent.gameObject);
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"Failed to find Phone UI components: {ex}");
                return;
            }

            // Get a list of all recipes for a given base product
            try
            {
                expandedRecipesList = Main.GetExpandedRecipes(entry);

                // Print the result to the console
                if (Main.LogExpansions)
                {
                    foreach (List<Main.ExpandedItem> recipe in expandedRecipesList)
                    {
                        string endProductName = entry.Definition.Name;
                        string recipeString = "";
                        foreach (Main.ExpandedItem item in recipe)
                        {
                            if (recipeString.Length > 0)
                            {
                                recipeString += " + ";
                            }
                            recipeString += $"{Main.GetIngredientItem(item.Original).name} (x{item.EffectiveQuantity:0.##})";
                        }
                        MelonLogger.Msg($"Expanded Recipe for \"{endProductName}\": {recipeString}");
                    }
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"Failed to get expanded recipe list: {ex}");
                return;
            }

            // Actually update the UI
            try
            {
                Main.BuildUIWithRecipe(entry, expandedRecipesList, detailPanel);

            } catch (Exception ex) {
                MelonLogger.Error($"Exception raised building UI component: {ex}");
                return;
            }
        }
    }
}
