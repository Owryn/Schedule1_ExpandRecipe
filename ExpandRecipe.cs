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

[assembly: MelonInfo(typeof(ExpandRecipe.Main), "ExpandRecipe", "0.2.2", "Robb Manes", "https://github.com/robbmanes/Schedule1_ExpandRecipe")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace ExpandRecipe
{
    public class Main : MelonMod
    {
        public string testedVersion = "0.4.6f13";
        public static ProductManager productManager;
        public static ProductManagerApp productManagerApp;

        public override void OnInitializeMelon()
        {
            MelonLogger.Msg($"Tested on Schedule I version \"{testedVersion}\"");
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
        public static List<List<StationRecipe.IngredientQuantity>> GetExpandedRecipes(ProductEntry productEntry)
        {
            Il2CppSystem.Collections.Generic.List<StationRecipe> baseRecipes = productEntry.Definition.Recipes;
            List<List<StationRecipe.IngredientQuantity>> retList = new();

            retList = GetExpandedRecipesInternal(baseRecipes);
            return retList;
        }

        // Ingredient slots hold a list now, older builds just had the single Item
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
        private static List<List<StationRecipe.IngredientQuantity>> GetExpandedRecipesInternal(Il2CppSystem.Collections.Generic.List<StationRecipe> baseRecipes)
        {
            // Unsure why this must be the case, check compatibility?
            List<List<StationRecipe.IngredientQuantity>> retList = new();

            // No recipes means we bail early
            if (baseRecipes.Count > 0)
            {
                foreach (StationRecipe recipe in baseRecipes)
                {
                    // Order our list to be base mixers first, always
                    // Not doing this causes out-of-order problems
                    // No List.OrderBy in IL2Cpp?
                    List<StationRecipe.IngredientQuantity> sortedIngredients = new List<StationRecipe.IngredientQuantity>();
                    foreach (StationRecipe.IngredientQuantity ingredient in recipe.Ingredients)
                    {
                        if (GetIngredientItem(ingredient).Category == EItemCategory.Product)
                        {
                            sortedIngredients = sortedIngredients.Append(ingredient).ToList();
                        }
                        else
                        {
                            sortedIngredients = sortedIngredients.Prepend(ingredient).ToList();
                        }
                    }

                    // Once we're properly ordered, we can process ingredients
                    foreach (StationRecipe.IngredientQuantity ingredient in sortedIngredients)
                    {
                        bool hitBottom = false;
                        ItemDefinition ingredientItem = GetIngredientItem(ingredient);

                        if (ingredientItem.Category == EItemCategory.Product)
                        {
                            // We are a product, do a lookup
                            Func<ProductDefinition, bool> value = x => x.ID == ingredientItem.ID;
                            var product = productManager.AllProducts.Find(value) ?? throw new Exception($"Could not find base product for \"'{ingredientItem.Name}'\"");

                            // Check if product has no recipes to iterate over
                            if (product.Recipes.Count <= 0)
                            {
                                // We have to be the last on the stack, go back up one entry on the list
                                // and add ourselves as the final product
                                if (retList.Count > 0)
                                {
                                    if (retList[retList.Count - 1].Count > 0)
                                    {
                                        retList[retList.Count - 1] = retList[retList.Count - 1].Prepend(ingredient).ToList();
                                    }
                                }
                                hitBottom = true;
                                break;
                            }

                            // Check the upcoming product recipe for looping
                            for (int i = 0; i < product.Recipes.Count; i++)
                            {
                                var checkRecipe = product.Recipes[i];
                                foreach (StationRecipe.IngredientQuantity checkIngredient in checkRecipe.Ingredients)
                                {
                                    // Does our next recipe contain ourselves?
                                    if (checkRecipe.Ingredients.Contains(ingredient))
                                    {
                                        // We're going to loop if we keep going, we've hit bottom
                                        //
                                        // This is a bit tricky because our last mixer is (always?) going to be the start
                                        // of the loop.  We probably want to eventually clean this up but I haven't
                                        // covered all of the corner cases yet.
                                        //
                                        // Add ourselves as the final base product overwriting the mixer and quit
                                        if (retList.Count > 0)
                                        {
                                            if (retList[retList.Count - 1].Count > 0)
                                            {
                                                retList[retList.Count - 1] = retList[retList.Count - 1].Prepend(ingredient).ToList();
                                            }
                                        }
                                        hitBottom = true;
                                        break;
                                    }
                                }
                            }

                            // We've already hit bottom, stop the whole loop before we recurse again
                            if (hitBottom) break;

                            // Recurse into our new product and get its recipes
                            var recursiveRecipes = GetExpandedRecipesInternal(product.Recipes);
                            foreach (List<StationRecipe.IngredientQuantity> recursiveRecipe in recursiveRecipes)
                            {
                                // Add all previous mixers
                                recursiveRecipe.AddRange(sortedIngredients);

                                // Remove our intermediate product as we've been expanded to mixers
                                recursiveRecipe.Remove(ingredient);

                                // Add our sanitized list(s) onto the retList
                                retList.Add(recursiveRecipe);
                            }
                        }
                        else
                        {
                            List<StationRecipe.IngredientQuantity> ingredientList = new();
                            ingredientList.Add(ingredient);
                            retList.Add(ingredientList);
                        }
                    }
                }
            }

            // Prior to returning our list of lists, we want to remove subset lists that aren't complete recipes
            foreach (List<StationRecipe.IngredientQuantity> listA in retList.ToList())
            {
                foreach (List<StationRecipe.IngredientQuantity> listB in retList.ToList())
                {
                    if (listA == listB)
                    {
                        // This is our same list, skip this operation
                        continue;
                    }

                    if (!listB.Except(listA).Any())
                    {
                        // Check if there are differences to avoid deleting a branching path
                        if (listB.Except(listA).ToList().Count > 0)
                        {
                            // We're a unique branch, don't delete
                            continue;
                        }
                        retList.Remove(listB);
                    }
                }
            }
            return retList;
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

        public static GameObject GetOrCreateExpandedRecipesUIGameObject(GameObject parentGameObject)
        {
            GameObject expandedRecipesUI;
            Transform expandedRecipeUITransform = parentGameObject.transform.Find("ExpandedRecipes");
            if (expandedRecipeUITransform == null)
            {
                expandedRecipesUI = GameObject.Instantiate(new GameObject(), parentGameObject.transform).gameObject;
                expandedRecipesUI.name = "ExpandedRecipes";

                VerticalLayoutGroup verticalLayoutGroup = expandedRecipesUI.gameObject.AddComponent<VerticalLayoutGroup>();
                verticalLayoutGroup.spacing = 8;
                verticalLayoutGroup.childScaleHeight = false;
                verticalLayoutGroup.childScaleWidth = false;
                verticalLayoutGroup.childControlHeight = false;
                verticalLayoutGroup.childControlWidth = false;
                verticalLayoutGroup.childForceExpandHeight = false;
                verticalLayoutGroup.childForceExpandWidth = false;
            }
            else
            {
                expandedRecipesUI = expandedRecipeUITransform.gameObject;

                // Clear existing recipes
                expandedRecipesUI.DestroyChildren();
            }
            expandedRecipesUI.gameObject.SetActive(true);

            return expandedRecipesUI;
        }

        // Cloned off the row's own mixer slot, that way the sizing stays whatever the game set
        private static void AddExtraMixer(ProductRecipe row, ItemDefinition mixer, ref int insertAt)
        {
            Transform mixerSlot = row._mixerIcon.transform;
            Transform rowTransform = mixerSlot.parent;
            int mixerIndex = mixerSlot.GetSiblingIndex();

            // The '+' sits right before the mixer icon, need one per extra mixer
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
                tooltip.text = mixer.Name;
            }
        }

        public static GameObject CreateExpandedRecipeUIGameObject(ProductRecipe rowToClone, GameObject parentGameObject, List<StationRecipe.IngredientQuantity> expandedRecipe, StationRecipe.ItemQuantity finalProduct)
        {
            ProductRecipe row = GameObject.Instantiate(rowToClone.gameObject, parentGameObject.transform).GetComponent<ProductRecipe>();
            row.gameObject.SetActive(true);

            // First ingredient on the list is the base product
            ItemDefinition baseProduct = GetIngredientItem(expandedRecipe[0]);
            row.SetProduct(baseProduct.Icon, baseProduct.Name);
            row.SetOutput(finalProduct.Item.Icon, finalProduct.Item.Name);

            if (expandedRecipe.Count < 2)
            {
                // Nothing mixed in, don't leave the template's mixer showing
                row._mixerIcon.gameObject.SetActive(false);
                return row.gameObject;
            }

            // Only one mixer slot per row, the rest get appended after it
            int insertAt = row._mixerIcon.transform.GetSiblingIndex();
            for (int i = 1; i < expandedRecipe.Count; i++)
            {
                ItemDefinition mixer = GetIngredientItem(expandedRecipe[i]);

                if (i == 1)
                {
                    row.SetMixer(mixer.Icon, mixer.Name);
                    continue;
                }

                AddExtraMixer(row, mixer, ref insertAt);
            }

            return row.gameObject;
        }

        public static void BuildUIWithRecipe(ProductEntry productEntry, List<List<StationRecipe.IngredientQuantity>> expandedRecipes, ProductAppDetailPanel detailPanel)
        {
            // Get the first product in the first recipe to convert to IngredientQuantity
            var product = productEntry.Definition.Recipes[0].Product;

            // RecipeEntries replaced the RecipesContainer children, entry 0 works as the template
            ProductRecipe rowToCloneUI = detailPanel.RecipeEntries[0];
            GameObject recipesContainerUI = rowToCloneUI.transform.parent.gameObject;

            CreateExpandedRecipesTextUIGameObject(detailPanel.RecipesLabel.gameObject, recipesContainerUI);

            // The recipesContainer rect holds 20 default recipes, and we need to add/manage just our own
            GameObject expandedRecipesUI = GetOrCreateExpandedRecipesUIGameObject(recipesContainerUI);

            foreach (List<StationRecipe.IngredientQuantity> expandedRecipe in expandedRecipes)
            {
                CreateExpandedRecipeUIGameObject(rowToCloneUI, expandedRecipesUI, expandedRecipe, product);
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
            List<List<StationRecipe.IngredientQuantity>> expandedRecipesList;
            ProductAppDetailPanel detailPanel;
            Main.productManagerApp = __instance;

            // Nothing to expand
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

                Transform existingExpandedRecipeEntry = detailPanel.RecipeEntries[0].transform.parent.Find("ExpandedRecipes");
                if (existingExpandedRecipeEntry != null)
                {
                    // There's an existing object already - disable it
                    existingExpandedRecipeEntry.gameObject.SetActive(false);
                }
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
                foreach (List<StationRecipe.IngredientQuantity> recipe in expandedRecipesList)
                {
                    string endProductName = entry.Definition.Name;
                    string recipeString = "";
                    foreach (StationRecipe.IngredientQuantity ingredient in recipe)
                    {
                        if (recipeString.Length > 0)
                        {
                            recipeString += " + ";
                        }
                        recipeString += $"{Main.GetIngredientItem(ingredient).name}";
                    }
                    MelonLogger.Msg($"Expanded Recipe for \"{endProductName}\": {recipeString}");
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