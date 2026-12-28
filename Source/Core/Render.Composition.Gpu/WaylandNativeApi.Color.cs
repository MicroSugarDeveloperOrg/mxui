namespace MicroSugar.Mxui.Rendering.IndependentGpu;

internal sealed unsafe partial class WaylandNativeApi
{
    private ColorInterfaces? _colors;
    internal ColorInterfaces Colors { get { lock (this) return _colors ??= new(SurfaceInterface); } }
    // Fixed v1 ABI subset. Never parse protocol XML or discover managed types at runtime.
    // Interface signatures derive from wayland-protocols (MIT); see WaylandColorProtocol.NOTICE.
    internal sealed class ColorInterfaces
    {
        internal readonly nint Manager, Feedback, Description, Information;
        internal ColorInterfaces(nint surface)
        {
            Manager = AllocateInterface("wp_color_manager_v1", 7, 5);
            Feedback = AllocateInterface("wp_color_management_surface_feedback_v1", 3, 1);
            Description = AllocateInterface("wp_image_description_v1", 2, 2);
            Information = AllocateInterface("wp_image_description_info_v1", 0, 11);
            SetMessage(Manager, 0, "destroy", "", null);
            SetMessage(Manager, 1, "get_output", "no", new nint[] { 0, 0 });
            SetMessage(Manager, 2, "get_surface", "no", new[] { (nint)0, surface });
            SetMessage(Manager, 3, "get_surface_feedback", "no", new[] { Feedback, surface });
            SetMessage(Manager, 4, "create_icc_creator", "n", new nint[] { 0 });
            SetMessage(Manager, 5, "create_parametric_creator", "n", new nint[] { 0 });
            SetMessage(Manager, 6, "create_windows_scrgb", "n", new[] { Description });
            var managerEvents = new[] { "supported_intent", "supported_feature", "supported_tf_named", "supported_primaries_named", "done" };
            for (var i = 0; i < managerEvents.Length; i++) SetMessage(Manager, i, managerEvents[i], i == 4 ? "" : "u", null, true);
            SetMessage(Feedback, 0, "destroy", "", null);
            SetMessage(Feedback, 1, "get_preferred", "n", new[] { Description });
            SetMessage(Feedback, 2, "get_preferred_parametric", "n", new[] { Description });
            SetMessage(Feedback, 0, "preferred_changed", "u", null, true);
            SetMessage(Description, 0, "destroy", "", null);
            SetMessage(Description, 1, "get_information", "n", new[] { Information });
            SetMessage(Description, 0, "failed", "us", null, true);
            SetMessage(Description, 1, "ready", "u", null, true);
            var names = new[] { "done", "icc_file", "primaries", "primaries_named", "tf_power", "tf_named", "luminances", "target_primaries", "target_luminance", "target_max_cll", "target_max_fall" };
            var signatures = new[] { "", "hu", "iiiiiiii", "u", "u", "u", "uuu", "iiiiiiii", "uu", "u", "u" };
            for (var i = 0; i < names.Length; i++) SetMessage(Information, i, names[i], signatures[i], null, true);
        }
    }
}
