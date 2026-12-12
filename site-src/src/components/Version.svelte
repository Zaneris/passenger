<script>
    // A version of a program Passenger supports, as tools/supported-versions.json names it by its keys ("godot.tested.0"),
    // in a data element whose words the site's translations leave out and the build writes in again in each language.
    import supported from "../../../tools/supported-versions.json";

    let { of } = $props();
    const value = of.split(".").reduce((at, key) => at[key], supported);
</script>
<data value={of}>{value}</data>
