-keepattributes *Annotation*,Signature,InnerClasses,EnclosingMethod

-keep class org.videolan.libvlc.** { *; }
-keep interface org.videolan.libvlc.** { *; }

-keep class **.VideoView** { *; }
-keep class **.MediaPlayer** { *; }

-keepclasseswithmembernames class * {
    native <methods>;
}

# Keep fields exposed by generated Android bindings. Managed code can access
# these fields through JNI even when Java bytecode has no direct field reads.
-keepclassmembers class * {
    public protected <fields>;
}
