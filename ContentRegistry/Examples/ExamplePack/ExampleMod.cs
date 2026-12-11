using ProbablyRegistry;

public sealed class ExampleMod : IMod
{
    public void Init(ModManifest manifest)
    {
        ContentRegistry.RegisterItemFactory(manifest, "factory_example", () =>
        {
            GameItem item = ItemDirectory.CreateEmptyItem(ContentRegistry.Qualify(manifest, "factory_example"));
            item.name = "注册前置 · 工厂示例";
            item.SetSpriteAndShape("Items/items_misc", "manual1");
            return item;
        });
    }

    public void OnEnable() { }
    public void OnDisable() { }
}
