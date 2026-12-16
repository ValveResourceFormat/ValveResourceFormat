import { h } from "vue";
import DefaultTheme from "vitepress/theme-without-fonts";
import HeaderLinks from "./HeaderLinks.vue";
import "./custom.css";

export default {
    extends: DefaultTheme,
    Layout() {
        return h(DefaultTheme.Layout, null, {
            "nav-bar-content-after": () => h(HeaderLinks),
            "nav-screen-content-after": () => h(HeaderLinks, { screen: true }),
        });
    },
};
